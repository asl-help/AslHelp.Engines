namespace AslHelp.Engines.Unreal.Errors;

/// <summary>
///     Represents a step of an <see cref="UnrealGame"/> attach that failed, or a global that a path didn't find.
/// </summary>
/// <remarks>
///     <see cref="IsNotReady"/> tells a host whether to attach again later, without the text of the message.
/// </remarks>
public abstract record AttachError : ResultError
{
    /// <summary>
    ///     Gets a value indicating whether the game hasn't set up what attach reads yet, like a name table that's still a null pointer.
    /// </summary>
    /// <remarks>
    ///     Attach again a little later then. It's false for a global that isn't found and for a profile that doesn't fit the game.
    /// </remarks>
    public abstract bool IsNotReady { get; }

    /// <summary>
    ///     Creates the error for a global that no route of its locator finds in the module.
    /// </summary>
    /// <param name="global">The key of the global under <c>globals</c> in the profile.</param>
    /// <param name="module">The name of the module.</param>
    /// <param name="cause">The error of the locator, which lists each route with its error.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    internal static AttachError GlobalNotLocated(string global, string module, ResultError cause)
    {
        return new GlobalNotLocatedError(global, module, cause);
    }

    /// <summary>
    ///     Creates the error for a name table whose name 0 doesn't read, like the null pointer of a game that's still starting.
    /// </summary>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    internal static AttachError NameTableNotReady(ResultError cause)
    {
        return new NameTableNotReadyError(cause);
    }

    /// <summary>
    ///     Creates the error for a name table whose name 0 isn't <c>None</c>, which means that the profile belongs to another build.
    /// </summary>
    /// <param name="name">The text read for name 0.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    internal static AttachError ProfileMisfit(string name)
    {
        return new ProfileMisfitError(name);
    }
}

file sealed record GlobalNotLocatedError(
    string Global,
    string Module,
    ResultError Cause) : AttachError
{
    public override bool IsNotReady => false;

    public override string Message => SR.FormatAttachGlobalNotLocated(Global, Module, Cause.Message);
}

file sealed record NameTableNotReadyError(
    ResultError Cause) : AttachError
{
    public override bool IsNotReady => true;

    public override string Message => SR.FormatAttachNameTableNotReady(Cause.Message);
}

file sealed record ProfileMisfitError(
    string Name) : AttachError
{
    public override bool IsNotReady => false;

    public override string Message => SR.FormatAttachProfileMisfit(Name);
}
