using AslHelp.Engines.Profiles.Errors;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace AslHelp.Engines.Profiles;

/// <summary>
///     Represents a set of profile documents of 1 or more engines and picks the document that fits a game.
/// </summary>
/// <remarks>
///     <para>
///         An engine library adds the documents it ships and a consumer adds its own through the same methods.
///         Every document goes through the mapper when it's added, so a bad document fails right away.
///         A document fits a target with the same engine and the same key. A document without a key fits every key of its engine.
///     </para>
///     <para>
///         The engine passes its version parser, so it decides how its version text reads and sorts.
///         <see cref="Select"/> treats the first part of a <see cref="ProfileVersion"/> as the major and the second as the minor.
///         It takes the newest listed minor at or below the major and the minor of the target, so a listed 1.2.0 fits 1.2.3 and 1.2.5,
///         and a target 1.3.0 that no document lists takes the newest listed minor below it, like 1.2.4.
///         Inside 1 minor, a listed version that matches the target in every part it lists wins, then the document added later,
///         so a consumer document replaces a shipped document for the minors it lists.
///     </para>
///     <para>
///         The catalog isn't thread-safe while documents get added.
///     </para>
/// </remarks>
/// <typeparam name="TProfile">The profile type of the engine.</typeparam>
public sealed class ProfileCatalog<TProfile>
{
    // Compare the major and the minor of the versions, because every patch of a minor has the layouts of that minor.
    private const int MinorParts = 2;

    private readonly List<ProfileEntry<TProfile>> _entries = [];
    private readonly Func<ProfileReader, Result<TProfile>> _mapper;
    private readonly Func<string, ProfileVersion?> _versionParser;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ProfileCatalog{TProfile}"/> class.
    /// </summary>
    /// <param name="mapper">The mapper of the engine, which gets the <see cref="ProfileReader"/> of each document and returns its profile.</param>
    /// <param name="versionParser">
    ///     The version parser of the engine, which returns <see langword="null"/> for text that isn't a version.
    ///     The catalog reads the versions of every document with it, so create the version of a <see cref="ProfileTarget"/> with it too.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="mapper"/> or <paramref name="versionParser"/> is <see langword="null"/>.
    /// </exception>
    public ProfileCatalog(Func<ProfileReader, Result<TProfile>> mapper, Func<string, ProfileVersion?> versionParser)
    {
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(versionParser);

        _mapper = mapper;
        _versionParser = versionParser;
    }

    /// <summary>
    ///     Adds every embedded resource of <paramref name="assembly"/> whose name starts with <paramref name="prefix"/>, like <c>Profiles/</c>.
    /// </summary>
    /// <remarks>
    ///     Adds the documents in ordinal order of their names. The source of a document is its resource name.
    /// </remarks>
    /// <param name="assembly">The assembly.</param>
    /// <param name="prefix">The start of the resource names.</param>
    /// <returns>
    ///     A success, also when no name starts with <paramref name="prefix"/>,
    ///     or a failure with the name of the first document that doesn't read. Then none of the documents is added.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="assembly"/> or <paramref name="prefix"/> is <see langword="null"/>.
    /// </exception>
    public Result AddEmbedded(Assembly assembly, string prefix)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(prefix);

        List<string> names = [.. Array.FindAll(assembly.GetManifestResourceNames(), name => name.StartsWith(prefix, StringComparison.Ordinal))];
        names.Sort(StringComparer.Ordinal);

        List<ProfileEntry<TProfile>> entries = [];

        foreach (string name in names)
        {
            using var stream = assembly.GetManifestResourceStream(name)!;

            if (!Read(name, stream).TryUnwrap(out var entry, out var error))
            {
                return error;
            }

            entries.Add(entry);
        }

        _entries.AddRange(entries);
        return Result.Ok();
    }

    /// <summary>
    ///     Adds the document in the file at <paramref name="path"/>.
    /// </summary>
    /// <remarks>
    ///     The source of the document is <paramref name="path"/>.
    /// </remarks>
    /// <param name="path">The path of the file.</param>
    /// <returns>
    ///     A success or a failure with the path when the file doesn't open or its document doesn't read. A failed document isn't added.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="path"/> is <see langword="null"/>.
    /// </exception>
    public Result AddFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        Result<ProfileEntry<TProfile>> result;

        try
        {
            using var stream = File.OpenRead(path);
            result = Read(path, stream);
        }
        // Catch ArgumentException and NotSupportedException too, because an empty or malformed path throws them.
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return ProfileDocumentError.SourceUnreadable(path, ex.Message);
        }

        if (!result.TryUnwrap(out var entry, out var error))
        {
            return error;
        }

        _entries.Add(entry);
        return Result.Ok();
    }

    /// <summary>
    ///     Picks the document that fits <paramref name="target"/>.
    /// </summary>
    /// <remarks>
    ///     Ranks the listed versions at or below the major and the minor of the target by their minor first,
    ///     where a part that a version leaves off counts as the part of the target, so 2017 fits every minor of its major.
    ///     Inside 1 minor, takes a version that matches the target in every part it lists, like 4.27 for 4.27.2, then the document added later,
    ///     then the newest version of that document.
    ///     Doesn't pick a document of another engine or key, even when it lists the version.
    /// </remarks>
    /// <param name="target">The engine, the version and the key of the game.</param>
    /// <returns>
    ///     The selection or a failure with the target when no document of its engine and key lists a version at or below its minor.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="target"/> is <see langword="null"/>.
    /// </exception>
    public Result<ProfileSelection<TProfile>> Select(ProfileTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);

        (ProfileEntry<TProfile> Entry, ProfileVersion Version)? pick = null;

        // Go through the documents from the last added, so a later document wins a tie.
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var entry = _entries[i];

            if (!Fits(entry, target))
            {
                continue;
            }

            foreach (var version in entry.Versions)
            {
                if (CompareMinor(version, target.Version, target.Version) <= 0
                    && (pick is not { } best || Outranks(version, entry, best.Version, best.Entry, target.Version)))
                {
                    pick = (entry, version);
                }
            }
        }

        if (pick is not { } selected)
        {
            return CatalogError.NoneFits(target);
        }

        bool isExact = CompareMinor(selected.Version, target.Version, target.Version) == 0;

        return new ProfileSelection<TProfile>(target, selected.Entry.Profile, selected.Entry.Source, selected.Version, isExact);
    }

    // Compare the parts up to the minor, where a part that a version leaves off counts as the part of the target,
    // because a version that leaves a part off stands for all of its values. A part that the target leaves off too doesn't count.
    private static int CompareMinor(ProfileVersion left, ProfileVersion right, ProfileVersion target)
    {
        for (int i = 0; i < MinorParts && i < target.Parts.Count; i++)
        {
            int leftPart = i < left.Parts.Count ? left.Parts[i] : target.Parts[i];
            int rightPart = i < right.Parts.Count ? right.Parts[i] : target.Parts[i];

            if (leftPart != rightPart)
            {
                return leftPart.CompareTo(rightPart);
            }
        }

        return 0;
    }

    // Rank by the minor first. Inside 1 minor, take the version that matches the target, then the later document,
    // which the loop reaches first, then the newer version of 1 document.
    private static bool Outranks(
        ProfileVersion version,
        ProfileEntry<TProfile> entry,
        ProfileVersion best,
        ProfileEntry<TProfile> bestEntry,
        ProfileVersion target)
    {
        int byMinor = CompareMinor(version, best, target);

        if (byMinor != 0)
        {
            return byMinor > 0;
        }

        bool isTarget = Matches(version, target);

        if (isTarget != Matches(best, target))
        {
            return isTarget;
        }

        return entry == bestEntry && version > best;
    }

    // Count a version that leaves parts off as the target when every part it lists matches, because a left-off part stands for all its values.
    private static bool Matches(ProfileVersion version, ProfileVersion target)
    {
        if (version.Parts.Count > target.Parts.Count)
        {
            return false;
        }

        for (int i = 0; i < version.Parts.Count; i++)
        {
            if (version.Parts[i] != target.Parts[i])
            {
                return false;
            }
        }

        return true;
    }

    private static bool Fits(ProfileEntry<TProfile> entry, ProfileTarget target)
    {
        return string.Equals(entry.Engine, target.Engine, StringComparison.Ordinal)
            && (entry.Key is null || string.Equals(entry.Key, target.Key, StringComparison.Ordinal));
    }

    // Put the source in front of a failure, so the message shows the file or the resource to fix.
    private Result<ProfileEntry<TProfile>> Read(string source, Stream utf8Json)
    {
        return ProfileReader.ReadEntry(source, () => JsonDocument.Parse(utf8Json), _mapper, _versionParser).TryUnwrap(out var entry, out var error)
            ? entry
            : ProfileDocumentError.SourceUnreadable(source, error.Message);
    }
}
