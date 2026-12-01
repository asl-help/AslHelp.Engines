using AslHelp.Engines.Unreal.Errors;
using AslHelp.Engines.Unreal.Objects;
using AslHelp.Engines.Unreal.Properties;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Logging;
using AslHelp.Memory;
using AslHelp.Memory.Locating;
using System;

namespace AslHelp.Engines.Unreal.Paths;

/// <summary>
///     Represents the object that a <see cref="MemberPath"/> starts at, found again on each read of the path.
/// </summary>
internal abstract class PathRoot
{
    /// <summary>
    ///     Reads the address of the object.
    /// </summary>
    /// <returns>
    ///     The address, <see cref="Address.Zero"/> for a global whose slot is 0 or a failure when the object isn't there.
    /// </returns>
    public abstract Result<Address> Read();

    /// <summary>
    ///     Creates the root at the object in the slot of a global, like <c>GWorld</c>.
    /// </summary>
    /// <remarks>
    ///     Reads the pointer in the slot on each read, so an object that the game sets later shows up.
    ///     Writes the address of the global to <paramref name="logger"/> on the first read that finds the slot,
    ///     like attach does for the name table and the object array.
    /// </remarks>
    /// <param name="globalSlot">The slot of the global.</param>
    /// <param name="globalName">The name of the global, like <c>GWorld</c>, for the log line and the error when the slot isn't found.</param>
    /// <param name="moduleName">The name of the module that the slot is searched in.</param>
    /// <param name="logger">The logger for the line of the global or <see langword="null"/> to log nothing.</param>
    /// <returns>
    ///     The root.
    /// </returns>
    public static PathRoot Global(
        GlobalPointer globalSlot,
        string globalName,
        string moduleName,
        Logger? logger)
    {
        return new GlobalRoot(globalSlot, globalName, moduleName, logger);
    }

    /// <summary>
    ///     Creates the root at 1 live object.
    /// </summary>
    /// <remarks>
    ///     Reads the slot of the object in the object array and its class pointer on each read. Fails when the slot has another object
    ///     or none or the address has an object of another class, so a read of a freed object doesn't return its last values
    ///     or the values of the next object at its address.
    /// </remarks>
    /// <param name="classReader">The reader of the game.</param>
    /// <param name="obj">The object.</param>
    /// <returns>
    ///     The root.
    /// </returns>
    public static PathRoot Object(ClassReader classReader, UnrealObject obj)
    {
        return new ObjectRoot(classReader, obj);
    }

    /// <summary>
    ///     Creates the root at the subsystem of the class called <paramref name="className"/> in the subsystem map of the game instance.
    /// </summary>
    /// <remarks>
    ///     Reads the game instance from <c>GEngine.GameInstance</c> and from <c>GWorld.OwningGameInstance</c> when the engine doesn't have
    ///     one, because <c>GWorld</c> is a passing world or null while a level loads. Keeps the subsystem while its class stays the same.
    /// </remarks>
    /// <param name="classReader">The reader of the game.</param>
    /// <param name="gEngine">The path that starts at <c>GEngine</c>.</param>
    /// <param name="gWorld">The path that starts at <c>GWorld</c>.</param>
    /// <param name="subsystemMapOffset">The offset of the subsystem map in the game instance.</param>
    /// <param name="className">The name of the class of the subsystem.</param>
    /// <returns>
    ///     The root.
    /// </returns>
    public static PathRoot Subsystem(
        ClassReader classReader,
        IMemberPath gEngine,
        IMemberPath gWorld,
        int subsystemMapOffset,
        string className)
    {
        return new SubsystemRoot(classReader, gEngine, gWorld, subsystemMapOffset, className);
    }
}

file sealed class GlobalRoot(
    GlobalPointer globalSlot,
    string globalName,
    string moduleName,
    Logger? logger) : PathRoot
{
    private ResultError? _cause;
    private ResultError? _error;
    private bool _isLocated;

    public override Result<Address> Read()
    {
        if (!globalSlot.Locate().TryUnwrap(out var globalAddress, out var cause))
        {
            // Keep the error until the next search, because the slot returns the same cause until then.
            if (!ReferenceEquals(cause, _cause))
            {
                _error = AttachError.GlobalNotLocated(globalName, moduleName, cause);
                _cause = cause;
            }

            return _error!;
        }

        // Write the global only on the first read that finds it, because the slot keeps its address after that.
        if (!_isLocated)
        {
            _isLocated = true;
            logger?.Log(LogLevel.Debug, $"{SR.FormatLogGlobalLocated(globalName, globalAddress)}");
        }

        return globalSlot.ReadPointer();
    }
}

file sealed class ObjectRoot(
    ClassReader classReader,
    UnrealObject obj) : PathRoot
{
    // Keep the error, because a path reads its root on every tick.
    private RootError? _goneError;

    public override Result<Address> Read()
    {
        if (!classReader.IsLive(obj).TryUnwrap(out bool live, out var error))
        {
            return error;
        }

        return live ? obj.Address : _goneError ??= RootError.ObjectGone(obj.Class.Name, obj.Address);
    }
}

file sealed class SubsystemRoot(
    ClassReader classReader,
    IMemberPath gEngine,
    IMemberPath gWorld,
    int subsystemMapOffset,
    string className) : PathRoot
{
    private const string SubsystemMapName = "SubsystemMap";

    private IMemberPath? _engineInstance;
    private RootError? _notFoundError;
    // Keep the subsystem with its class, so a later read only checks the class.
    private (Address Address, Address Class)? _subsystem;
    private SparseArray? _subsystemMap;
    private byte[] _subsystemPairs = [];
    private IMemberPath? _worldInstance;

    public override Result<Address> Read()
    {
        if (_subsystem is { } kept)
        {
            if (classReader.ObjectReader.ClassOf(kept.Address).TryUnwrap(out var klass, out _) && klass == kept.Class)
            {
                return kept.Address;
            }

            _subsystem = null;
        }

        if (!classReader.Find(className).TryUnwrap(out var subsystemClass, out var error))
        {
            return error;
        }

        if (!ReadGameInstance().TryUnwrap(out var gameInstance, out error))
        {
            return error;
        }

        if (gameInstance == Address.Zero)
        {
            return _notFoundError ??= RootError.SubsystemNotFound(className);
        }

        if (!FindSubsystem(gameInstance, subsystemClass.Address).TryUnwrap(out var subsystem, out error))
        {
            return error;
        }

        if (subsystem == Address.Zero)
        {
            return _notFoundError ??= RootError.SubsystemNotFound(className);
        }

        _subsystem = (subsystem, subsystemClass.Address);

        return subsystem;
    }

    // Read the game instance of the engine first, because it outlives every world. Return 0 when neither has one and the failure of the
    // engine when neither reads.
    private Result<Address> ReadGameInstance()
    {
        _engineInstance ??= gEngine.Member("GameInstance");

        var fromEngine = _engineInstance.Read<Address>();

        if (fromEngine.TryUnwrap(out var gameInstance, out var engineError) && gameInstance != Address.Zero)
        {
            return gameInstance;
        }

        _worldInstance ??= gWorld.Member("OwningGameInstance");

        var fromWorld = _worldInstance.Read<Address>();

        if (fromWorld.TryUnwrap(out gameInstance, out var worldError))
        {
            return gameInstance;
        }

        return engineError is null ? worldError : engineError;
    }

    // Find the pair whose key is the class, because the map keys each subsystem by its class.
    // A pair is the class pointer, the subsystem pointer and the 2 ints of its hash chain.
    private Result<Address> FindSubsystem(Address gameInstance, Address subsystemClass)
    {
        var memory = classReader.Memory;

        if (_subsystemMap is null)
        {
            if (!classReader.KindLayouts.Find((MapKind)PropertyKinds.Find("MapProperty")).TryUnwrap(out var layout, out var error))
            {
                return error;
            }

            _subsystemMap = new SparseArray(
                SubsystemMapName,
                layout.Set.SparseArray,
                subsystemMapOffset + layout.Pairs + layout.Set.Elements,
                ClassReader.MaxElements);
        }

        if (!_subsystemMap.ReadSlots(memory, gameInstance).TryUnwrap(out var slots, out var slotsError))
        {
            return slotsError;
        }

        int pointerSize = memory.Layout.PointerSize;
        int stride = (2 * pointerSize) + (2 * sizeof(int));
        int length = slots.SlotCount * stride;

        if (_subsystemPairs.Length < length)
        {
            _subsystemPairs = new byte[length];
        }

        var pairs = _subsystemPairs.AsSpan(0, length);

        // Read every pair with 1 read, because a tick before the game makes the subsystem would read each used slot otherwise.
        if (length > 0 && memory.Read(slots.Data, pairs).TryUnwrapErr(out var pairsError))
        {
            return ValueError.Unreadable(gameInstance, SubsystemMapName, slots.Data, pairsError);
        }

        for (int slot = 0; slot < slots.SlotCount; slot++)
        {
            if (!_subsystemMap.IsUsed(slot))
            {
                continue;
            }

            var pair = pairs.Slice(slot * stride, stride);

            if (ObjectSlots.PointerAt(pair.Slice(0, pointerSize), memory.Layout.ByteOrder) == subsystemClass)
            {
                return ObjectSlots.PointerAt(pair.Slice(pointerSize, pointerSize), memory.Layout.ByteOrder);
            }
        }

        return Address.Zero;
    }
}
