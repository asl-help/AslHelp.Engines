using AslHelp.Engines.Profiles;
using AslHelp.Engines.Unreal.Errors;
using AslHelp.Memory;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace AslHelp.Engines.Unreal;

/// <summary>
///     Provides the engine version and the key of a running game, which <see cref="ProfileCatalog{TProfile}.Select"/> picks a document for.
/// </summary>
public static class UnrealTarget
{
    /// <summary>
    ///     The value of <c>engine</c> in the documents of Unreal Engine 3.
    /// </summary>
    public const string Unreal3 = "unreal3";

    /// <summary>
    ///     The value of <c>engine</c> in the documents of Unreal Engine 4 and 5.
    /// </summary>
    public const string Unreal4 = "unreal4";

    private const string ReleaseMarker = "Release-";

    // Look up layouts by reference, because MemoryLayouts has 1 instance per entry.
    private static readonly Dictionary<MemoryLayout, string> _architectures = new(ReferenceEqualityComparer.Instance)
    {
        [MemoryLayouts.X64] = "x64",
        [MemoryLayouts.X86] = "x86",
    };

    /// <summary>
    ///     Reads or takes the engine version of the game and builds its key.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Without <paramref name="version"/>, reads the file version of <paramref name="module"/>.
    ///         Takes the release version of a file version text like <c>++UE5+Release-5.8-CL-58902052</c> and adds the patch of the numbers
    ///         when they match the release version. Without a release version, numbers with major 4 or 5 are the version,
    ///         like 4.19.2.0 for 4.19.2. Unreal Engine 3 stamps 1.0, its engine build and 0, which reads as 3 and the build, like <c>3.8225</c>.
    ///         Any other numbers are the game's own version, so the file doesn't have an engine stamp.
    ///         A game can stamp its own numbers in the engine form too, so the check after attach can still fail with the detected version.
    ///     </para>
    ///     <para>
    ///         The key is <c>win-x64</c> for <see cref="MemoryLayouts.X64"/> or <c>win-x86</c> for <see cref="MemoryLayouts.X86"/>,
    ///         then the configuration.
    ///         A name that ends with <c>-Debug</c> or <c>-DebugGame</c> is development and any other name is shipping.
    ///         Only those 2 endings are sure. UBT leaves the configuration out of the name of a development build, like <c>Game.exe</c>,
    ///         so a name without a configuration is a guess. Released games are shipping builds, so the guess is shipping.
    ///         Pass <paramref name="configuration"/> for a development build.
    ///     </para>
    ///     <para>
    ///         The shipped documents only cover those 2 layouts, so any other layout fails, even an equal layout that isn't the same instance.
    ///         For a game with another layout, add its document to the catalog, build the <see cref="ProfileTarget"/>
    ///         with <see cref="Unreal3"/> or <see cref="Unreal4"/> and the key of the document and pass the profile that <see cref="ProfileCatalog{TProfile}.Select"/> picks to <see cref="UnrealGame.Attach"/>.
    ///     </para>
    /// </remarks>
    /// <param name="memory">The memory of the game, for its layout.</param>
    /// <param name="module">The module whose file has the version resource, usually the executable.</param>
    /// <param name="version">The engine version, like <c>4.27.2</c> or <c>3.8225</c>, to use instead of the stamp.</param>
    /// <param name="configuration">The configuration to use instead of the one of the module name.</param>
    /// <returns>
    ///     The target or a failure when the layout of <paramref name="memory"/> doesn't have a built-in profile,
    ///     the file doesn't read or doesn't have an engine version or <paramref name="version"/> isn't an engine version.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="memory"/> or <paramref name="module"/> is <see langword="null"/>.
    /// </exception>
    public static Result<ProfileTarget> Detect(
        IMemory memory,
        MemoryModule module,
        string? version = null,
        UnrealConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(module);

        // Check the layout before the file read, because the file errors would point the caller to a version that can't help.
        if (!_architectures.ContainsKey(memory.Layout))
        {
            return TargetError.LayoutNotMapped();
        }

        ModuleFileVersion? fileVersion = null;

        if (version is null && !ReadVersionResource(module).TryUnwrap(out fileVersion, out var error))
        {
            return error;
        }

        return FromFileVersion(fileVersion, module.Name, memory.Layout, version, configuration);
    }

    /// <summary>
    ///     Reads an engine version the way the Unreal documents and games write it, like <c>4.27.2</c> or <c>3.8225</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Every run of digits is 1 part and anything between the runs only separates them, so <c>4-27-2</c> and <c>4.27.2</c> are equal.
    ///         Text after the last number doesn't count, so <c>4.27.2-hotfix</c> equals <c>4.27.2</c> too.
    ///     </para>
    ///     <para>
    ///         Unreal Engine 3 versions are 3 and the engine build, like <c>3.8225</c>, so they sort by build.
    ///         <see cref="ProfileCatalog{TProfile}"/> takes it as the version parser of the Unreal documents.
    ///     </para>
    /// </remarks>
    /// <param name="text">The version text, like <c>4.27.2</c>.</param>
    /// <returns>
    ///     The version or <see langword="null"/> when <paramref name="text"/> doesn't have an ASCII digit
    ///     or has a number past <see cref="int.MaxValue"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="text"/> is <see langword="null"/>.
    /// </exception>
    public static ProfileVersion? ParseVersion(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return ReadParts(text) is { } parts ? new ProfileVersion(text, [.. parts]) : null;
    }

    /// <summary>
    ///     Builds the target from a file version the way <see cref="Detect"/> does.
    /// </summary>
    /// <param name="fileVersion">The file version of the module or <see langword="null"/> when <paramref name="version"/> is passed.</param>
    /// <param name="moduleName">The name of the module, like <c>Game-Win64-Shipping.exe</c>.</param>
    /// <param name="memoryLayout">The layout of the memory, which picks the architecture of the key.</param>
    /// <param name="version">The engine version to use instead of the stamp.</param>
    /// <param name="configuration">The configuration to use instead of the one of the module name.</param>
    /// <returns>
    ///     The target or the failure of <see cref="Detect"/>.
    /// </returns>
    internal static Result<ProfileTarget> FromFileVersion(
        ModuleFileVersion? fileVersion,
        string moduleName,
        MemoryLayout memoryLayout,
        string? version,
        UnrealConfiguration? configuration)
    {
        if (!_architectures.TryGetValue(memoryLayout, out string? architecture))
        {
            return TargetError.LayoutNotMapped();
        }

        string configurationName = (configuration ?? ConfigurationOf(moduleName)) == UnrealConfiguration.Development ? "development" : "shipping";
        string key = $"win-{architecture}-{configurationName}";

        return version is null ? ReadFileVersion(fileVersion!, moduleName, key) : ReadVersion(version, key);
    }

    private static Result<ModuleFileVersion> ReadVersionResource(MemoryModule module)
    {
        if (module.Path is not { } path)
        {
            return TargetError.ModulePathUnknown(module.Name);
        }

        try
        {
            // Keep the file open while GetVersionInfo reads it, because GetVersionInfo returns an empty version for a file it can't open.
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            var info = FileVersionInfo.GetVersionInfo(path);
            string? text = string.IsNullOrEmpty(info.FileVersion) ? null : info.FileVersion;

            return new ModuleFileVersion(text, new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart));
        }
        // Catch ArgumentException and NotSupportedException too, because an empty or malformed path throws them.
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return TargetError.ModuleFileUnreadable(path, ex.Message);
        }
    }

    // Reads every run of digits as 1 part.
    private static List<int>? ReadParts(string text)
    {
        List<int> parts = [];
        int part = -1;

        foreach (char c in text)
        {
            if (c is < '0' or > '9')
            {
                if (part >= 0)
                {
                    parts.Add(part);
                    part = -1;
                }

                continue;
            }

            int digit = c - '0';

            if (part > (int.MaxValue - digit) / 10)
            {
                return null;
            }

            part = (part < 0 ? 0 : part * 10) + digit;
        }

        if (part >= 0)
        {
            parts.Add(part);
        }

        return parts.Count == 0 ? null : parts;
    }

    private static UnrealConfiguration ConfigurationOf(string moduleName)
    {
        string name = Path.GetFileNameWithoutExtension(moduleName);

        return name.EndsWith("-Debug", StringComparison.OrdinalIgnoreCase) || name.EndsWith("-DebugGame", StringComparison.OrdinalIgnoreCase)
            ? UnrealConfiguration.Development
            : UnrealConfiguration.Shipping;
    }

    private static Result<ProfileTarget> ReadFileVersion(ModuleFileVersion fileVersion, string moduleName, string key)
    {
        var numbers = fileVersion.Numbers;

        if (ReadReleaseVersion(fileVersion.Text) is { } release)
        {
            int major = release.Parts[0];
            int minor = release.Parts.Count > 1 ? release.Parts[1] : 0;

            var version = numbers.Major == major && numbers.Minor == minor
                ? new ProfileVersion($"{major}.{minor}.{numbers.Build}", major, minor, numbers.Build)
                : new ProfileVersion($"{major}.{minor}", major, minor);

            return new ProfileTarget(Unreal4, version, key);
        }

        if (numbers.Major is 4 or 5)
        {
            return new ProfileTarget(
                Unreal4,
                new ProfileVersion($"{numbers.Major}.{numbers.Minor}.{numbers.Build}", numbers.Major, numbers.Minor, numbers.Build),
                key);
        }

        if (numbers is { Major: 1, Minor: 0, Build: > 0, Revision: 0 })
        {
            return new ProfileTarget(
                Unreal3,
                new ProfileVersion($"3.{numbers.Build.ToString(CultureInfo.InvariantCulture)}", 3, numbers.Build),
                key);
        }

        return TargetError.StampMissing(moduleName);
    }

    // Read the version after Release- up to the first character that isn't a digit or a dot, like 5.8 in ++UE5+Release-5.8-CL-58902052.
    private static ProfileVersion? ReadReleaseVersion(string? text)
    {
        int start = text?.IndexOf(ReleaseMarker, StringComparison.Ordinal) ?? -1;

        if (start < 0)
        {
            return null;
        }

        start += ReleaseMarker.Length;
        int end = start;

        while (end < text!.Length && (char.IsDigit(text[end]) || text[end] == '.'))
        {
            end++;
        }

        return ParseVersion(text.Substring(start, end - start)) is { Parts: [4 or 5, ..] } release ? release : null;
    }

    private static Result<ProfileTarget> ReadVersion(string text, string key)
    {
        // Take only versions with a minor, because the pick compares the minors. Refuse a year as the major, because a UDK release
        // like 2010-09 isn't a version.
        return ParseVersion(text) switch
        {
            { Parts: [3, _, ..] } version => new ProfileTarget(Unreal3, version, key),
            { Parts: [>= 4 and < 2000, _, ..] } version => new ProfileTarget(Unreal4, version, key),
            _ => TargetError.VersionInvalid(text),
        };
    }
}
