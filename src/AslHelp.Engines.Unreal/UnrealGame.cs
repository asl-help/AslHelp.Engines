using AslHelp.Engines.Unreal.Errors;
using AslHelp.Engines.Unreal.Objects;
using AslHelp.Engines.Unreal.Paths;
using AslHelp.Engines.Unreal.Properties;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Logging;
using AslHelp.Memory;
using AslHelp.Memory.Locating;
using System;
using System.Collections.Generic;

namespace AslHelp.Engines.Unreal;

/// <summary>
///     Represents a running game with the readers and globals of 1 profile.
/// </summary>
/// <remarks>
///     The game isn't thread-safe, because it keeps each class and package it reads.
/// </remarks>
public sealed class UnrealGame
{
    // Search the module again for an unfound GWorld or GEngine after this long, because a search can take the whole module.
    private static readonly TimeSpan _globalRetryInterval = TimeSpan.FromSeconds(1);

    private readonly ClassReader _classReader;
    private readonly int? _subsystemMapOffset;

    // Keep 1 path per class name, so the paths of 2 lookups share their reads.
    private readonly Dictionary<string, IMemberPath> _subsystems = [];

    private UnrealGame(
        IMemoryReader memory,
        ObjectReader objectReader,
        IPropertyReader propertyReader,
        IObjectItemArray objectArray,
        ClassReader classReader,
        PathRoot gWorldRoot,
        PathRoot gEngineRoot,
        int? subsystemMapOffset)
    {
        Memory = memory;
        ObjectReader = objectReader;
        PropertyReader = propertyReader;
        ObjectArray = objectArray;
        _classReader = classReader;
        GWorld = new MemberPath(classReader, gWorldRoot, UnrealProfile.WorldGlobal);
        GEngine = new MemberPath(classReader, gEngineRoot, UnrealProfile.EngineGlobal);
        _subsystemMapOffset = subsystemMapOffset;
    }

    /// <summary>
    ///     Gets the path that starts at the <c>GEngine</c> global.
    /// </summary>
    /// <remarks>
    ///     Each read of the path reads the pointer in the slot again, so an engine that the game creates later shows up.
    /// </remarks>
    public IMemberPath GEngine { get; }

    /// <summary>
    ///     Gets the path that starts at the <c>GWorld</c> global, like <c>GWorld.Member("AuthorityGameMode")</c>.
    /// </summary>
    /// <remarks>
    ///     Each read of the path reads the pointer in the slot again, so a world that the game loads later shows up.
    ///     On Unreal Engine 3 the class <c>World</c> doesn't have any reflected properties, so start at <see cref="GEngine"/>
    ///     or at an object of <see cref="UnrealClass.GetInstances"/>.
    /// </remarks>
    public IMemberPath GWorld { get; }

    /// <summary>
    ///     Gets the memory of the game.
    /// </summary>
    internal IMemoryReader Memory { get; }

    /// <summary>
    ///     Gets the object array.
    /// </summary>
    internal IObjectItemArray ObjectArray { get; }

    /// <summary>
    ///     Gets the reader of objects.
    /// </summary>
    internal ObjectReader ObjectReader { get; }

    /// <summary>
    ///     Gets the reader of properties.
    /// </summary>
    internal IPropertyReader PropertyReader { get; }

    /// <summary>
    ///     Attaches to a game by finding the globals of <paramref name="profile"/> in <paramref name="module"/>.
    /// </summary>
    /// <remarks>
    ///     Searches the module for the name table and the object array and reads name 0 of the name table, which is <c>None</c> in every build,
    ///     because a profile of another version or configuration can find the globals of the game and read wrong values.
    ///     A name 0 that doesn't read fails with an <see cref="AttachError"/> whose <see cref="AttachError.IsNotReady"/> is true,
    ///     because a game that's still starting doesn't have a name table yet.
    ///     Attach again a little later then. Attach doesn't read other game data, so a game that's still loading attaches too.
    ///     <c>GWorld</c> and <c>GEngine</c> are searched on the first read through them. A <c>GWorld</c> or <c>GEngine</c> of 0 doesn't fail,
    ///     because the game sets it later. Neither does a <c>GWorld</c> or <c>GEngine</c> that isn't found. A read through it fails
    ///     and searches the module again after 1 second.
    ///     Pick the profile with <see cref="UnrealTarget.Detect"/> and the catalog of <see cref="UnrealProfile.CreateCatalog"/>.
    /// </remarks>
    /// <param name="memory">The memory of the game.</param>
    /// <param name="module">The module that the routes of the globals start at, usually the executable.</param>
    /// <param name="profile">The profile of the build of the game.</param>
    /// <param name="logger">
    ///     The logger for each global that attach finds and each route it tries. The globals that attach doesn't search,
    ///     like <c>GWorld</c> and <c>GEngine</c>, write their lines on the first read that needs them. Pass <see langword="null"/> to log nothing.
    /// </param>
    /// <returns>
    ///     The game or a failure when the name table or the object array isn't found, name 0 doesn't read or isn't <c>None</c>
    ///     or a layout of <paramref name="profile"/> doesn't fit the pointer size of <paramref name="memory"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="memory"/>, <paramref name="module"/> or <paramref name="profile"/> is <see langword="null"/>.
    /// </exception>
    public static Result<UnrealGame> Attach(
        IMemoryReader memory,
        MemoryModule module,
        UnrealProfile profile,
        Logger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(profile);

        if (!profile.NameTableLocator.Locate(memory, module, logger).TryUnwrap(out var nameTableGlobal, out var error))
        {
            return AttachError.GlobalNotLocated(profile.NameTableShape.Global, module.Name, error);
        }

        logger?.Log(LogLevel.Debug, $"{SR.FormatLogGlobalLocated(profile.NameTableShape.Global, nameTableGlobal)}");

        if (!profile.ObjectArrayLocator.Locate(memory, module, logger).TryUnwrap(out var objectArrayGlobal, out error))
        {
            return AttachError.GlobalNotLocated(profile.ObjectArrayGlobal, module.Name, error);
        }

        logger?.Log(LogLevel.Debug, $"{SR.FormatLogGlobalLocated(profile.ObjectArrayGlobal, objectArrayGlobal)}");

        // Locate GWorld and GEngine on the first read, so a game whose route of 1 of them misses still attaches and reads through the other.
        GlobalPointer gWorldSlot = new(memory, module, profile.WorldLocator, _globalRetryInterval, logger);
        GlobalPointer gEngineSlot = new(memory, module, profile.EngineLocator, _globalRetryInterval, logger);

        var nameTable = profile.NameTableShape.Create(memory, nameTableGlobal);

        // Fail a name 0 that doesn't read apart from a misfit, because the name table of a game that's still starting can be a null pointer.
        if (!nameTable.Read(0).TryUnwrap(out string? nameZero, out error))
        {
            return AttachError.NameTableNotReady(error);
        }

        if (nameZero != "None")
        {
            return AttachError.ProfileMisfit(nameZero);
        }

        ObjectReader objectReader = new(memory, nameTable, profile.ObjectLayout);
        StructReader structReader = new(memory, objectReader, profile.StructLayout, profile.ChildLayout);

        SerialNumberBlocks? serialNumberBlocks = profile.SerialNumberBlocksLocator is { } serialNumberBlocksLocator
            ? new(memory, new GlobalPointer(memory, module, serialNumberBlocksLocator, _globalRetryInterval, logger), module.Name, logger)
            : null;

        var objectArrayAddress = objectArrayGlobal + profile.ObjectArrayOffset;

        if (!profile.ObjectArrayShape.Create(memory, objectArrayAddress, serialNumberBlocks).TryUnwrap(out var objectArray, out error))
        {
            return error;
        }

        var propertyReader = profile.PropertyShape.Create(memory, nameTable, objectReader, structReader);

        ClassReader classReader = new(
            memory,
            nameTable,
            objectReader,
            structReader,
            propertyReader,
            objectArray,
            profile.KindLayouts);

        return new UnrealGame(
            memory,
            objectReader,
            propertyReader,
            objectArray,
            classReader,
            PathRoot.Global(gWorldSlot, UnrealProfile.WorldGlobal, module.Name, logger),
            PathRoot.Global(gEngineSlot, UnrealProfile.EngineGlobal, module.Name, logger),
            profile.SubsystemMapOffset);
    }

    /// <summary>
    ///     Reads the real class of <paramref name="obj"/>.
    /// </summary>
    /// <remarks>
    ///     The class can derive from the class that the property pointing at the object declares.
    ///     Keeps each class it finds for the game, so the next call for an object of that class reads only the class pointer and the class name.
    ///     Returns a new class when the name changed, because the game can free a Blueprint class and reuse its address.
    /// </remarks>
    /// <param name="obj">The address of the object.</param>
    /// <returns>
    ///     The class or a failure when <paramref name="obj"/> is <see cref="Address.Zero"/>, its class pointer is 0 or a read fails.
    /// </returns>
    public Result<UnrealClass> ClassOf(Address obj)
    {
        return _classReader.ClassOf(obj);
    }

    /// <summary>
    ///     Finds the loaded class called <paramref name="name"/>.
    /// </summary>
    /// <remarks>
    ///     Ignores case like the engine, but a class with the exact name wins.
    ///     Returns an object of the object array whose class is <c>Class</c> or derives from it,
    ///     as <c>BlueprintGeneratedClass</c> does. When 2 classes have the name, returns the one a call found first, in array order within 1 call.
    ///     A name that only matches in another case reads every kept class name on each call.
    ///     The first call reads every object of the array and keeps the name of every class and every package.
    ///     A later call checks the name and the class of a kept class. A miss reads the array again,
    ///     the objects in array slots that changed and the name of each kept Blueprint class.
    ///     Skips an object that doesn't read and fails with that read only when nothing matches.
    ///     A miss doesn't get kept, so a class that loads later shows up on the next call.
    ///     A new class that takes both the slot and the address of a freed object that wasn't a Blueprint class isn't found
    ///     until a call reads every slot again.
    /// </remarks>
    /// <param name="name">The name of the class without a prefix, like <c>Actor</c> or <c>BP_Player_C</c>.</param>
    /// <returns>
    ///     The class or a failure when no loaded class has the name or a read of the search fails.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    public Result<UnrealClass> FindClass(string name)
    {
        return _classReader.Find(name);
    }

    /// <summary>
    ///     Finds the loaded package called <paramref name="name"/>.
    /// </summary>
    /// <remarks>
    ///     Ignores case, like the engine. Searches the object array and keeps what it finds like <see cref="FindClass"/>.
    ///     Finds only packages without an outer object, so the groups inside an Unreal Engine 3 package don't match.
    /// </remarks>
    /// <param name="name">The name of the package, like <c>/Script/Engine</c> or <c>Engine</c> on Unreal Engine 3.</param>
    /// <returns>
    ///     The package or a failure when no loaded package has the name or a read of the search fails.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    public Result<UnrealPackage> FindPackage(string name)
    {
        return _classReader.FindPackage(name);
    }

    /// <summary>
    ///     Creates the path that starts at the subsystem of the class called <paramref name="className"/> in the subsystem map of the game instance.
    /// </summary>
    /// <remarks>
    ///     Doesn't read memory. A read of the path takes the game instance from <c>GEngine.GameInstance</c> or else from
    ///     <c>GWorld.OwningGameInstance</c>, finds the subsystem in its map and keeps it, so a subsystem that the game creates later shows up
    ///     and a read finds a replaced subsystem again.
    ///     Finds the class like <see cref="FindClass"/>. Returns the same path on each call with an ordinally equal name.
    ///     This method isn't thread-safe.
    /// </remarks>
    /// <param name="className">The name of the class without a prefix, like <c>MySubsystem</c>.</param>
    /// <returns>
    ///     The path or a failure when the profile doesn't have <c>UGameInstance.SubsystemCollection</c>
    ///     and <c>FSubsystemCollectionBase.SubsystemMap</c>, like a profile before 4.22.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="className"/> is <see langword="null"/>.
    /// </exception>
    public Result<IMemberPath> FindSubsystem(string className)
    {
        ArgumentNullException.ThrowIfNull(className);

        if (_subsystemMapOffset is not { } subsystemMapOffset)
        {
            return RootError.SubsystemsUnavailable();
        }

        if (!_subsystems.TryGetValue(className, out var path))
        {
            path = new MemberPath(_classReader, PathRoot.Subsystem(_classReader, GEngine, GWorld, subsystemMapOffset, className), className);
            _subsystems.Add(className, path);
        }

        return Result.Ok(path);
    }

    /// <summary>
    ///     Lists the loaded packages.
    /// </summary>
    /// <remarks>
    ///     Searches the object array like <see cref="FindPackage"/>.
    /// </remarks>
    /// <returns>
    ///     The packages in array order or a failure when the array doesn't read or an object doesn't read and the list is empty.
    /// </returns>
    public Result<IReadOnlyList<UnrealPackage>> GetPackages()
    {
        return _classReader.GetPackages();
    }
}
