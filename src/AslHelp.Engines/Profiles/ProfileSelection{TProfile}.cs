namespace AslHelp.Engines.Profiles;

/// <summary>
///     Represents the profile that a <see cref="ProfileCatalog{TProfile}"/> picked for a target.
/// </summary>
/// <typeparam name="TProfile">The profile type of the engine.</typeparam>
/// <param name="Target">The target.</param>
/// <param name="Profile">The profile of the picked document.</param>
/// <param name="Source">The file path or the resource name of the picked document.</param>
/// <param name="Version">The listed version of the picked document that the pick went by.</param>
/// <param name="IsExact">
///     <see langword="true"/> when <paramref name="Version"/> has the major and the minor of the target,
///     <see langword="false"/> when it's a lower version, like 5.8.4 for 5.9.0.
/// </param>
public sealed record ProfileSelection<TProfile>(
    ProfileTarget Target,
    TProfile Profile,
    string Source,
    ProfileVersion Version,
    bool IsExact)
{
    /// <summary>
    ///     Gets the warning to show the user when the picked version is lower than the minor of the target, with both versions in it.
    /// </summary>
    /// <value>
    ///     The warning or <see langword="null"/> when <see cref="IsExact"/> is <see langword="true"/>.
    /// </value>
    public string? Warning => IsExact ? null : SR.FormatSelectionLowerVersion(Target, Version);
}
