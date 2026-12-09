namespace AslHelp.Engines.Unreal.Errors;

/// <summary>
///     Represents a game whose engine version or key <see cref="UnrealTarget.Detect"/> can't find.
/// </summary>
internal abstract record TargetError : ResultError
{
    /// <summary>
    ///     Creates the error for a memory layout that the shipped documents don't cover.
    /// </summary>
    /// <returns>
    ///     The error.
    /// </returns>
    public static TargetError LayoutNotMapped()
    {
        return new LayoutNotMappedError();
    }

    /// <summary>
    ///     Creates the error for a module file that doesn't open or read.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="reason">The message of the failed read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static TargetError ModuleFileUnreadable(string path, string reason)
    {
        return new ModuleFileUnreadableError(path, reason);
    }

    /// <summary>
    ///     Creates the error for a module whose path Windows didn't return, so its file version can't be read.
    /// </summary>
    /// <param name="module">The file name of the module.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static TargetError ModulePathUnknown(string module)
    {
        return new ModulePathUnknownError(module);
    }

    /// <summary>
    ///     Creates the error for a module file without an engine version in its version resource, like a game that stamps its own version.
    /// </summary>
    /// <param name="module">The name of the module.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static TargetError StampMissing(string module)
    {
        return new StampMissingError(module);
    }

    /// <summary>
    ///     Creates the error for a passed version that isn't an Unreal Engine version.
    /// </summary>
    /// <param name="version">The text of the version.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static TargetError VersionInvalid(string version)
    {
        return new VersionInvalidError(version);
    }
}

file sealed record LayoutNotMappedError : TargetError
{
    public override string Message => SR.TargetLayoutNotMapped;
}

file sealed record ModuleFileUnreadableError(
    string Path,
    string Reason) : TargetError
{
    public override string Message => SR.FormatTargetModuleFileUnreadable(Path, Reason);
}

file sealed record ModulePathUnknownError(
    string Module) : TargetError
{
    public override string Message => SR.FormatTargetModulePathUnknown(Module);
}

file sealed record StampMissingError(
    string Module) : TargetError
{
    public override string Message => SR.FormatTargetStampMissing(Module);
}

file sealed record VersionInvalidError(
    string Version) : TargetError
{
    public override string Message => SR.FormatTargetVersionInvalid(Version);
}
