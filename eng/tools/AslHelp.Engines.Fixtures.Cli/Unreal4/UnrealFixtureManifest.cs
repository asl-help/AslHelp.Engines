using System.IO;
using System.Text.Json;

namespace AslHelp.Engines.Fixtures.Cli.Unreal4;

/// <summary>
///     Represents <c>fixture.json</c>, the engine version and the tag of a built player, which the check of the player reads.
/// </summary>
/// <param name="EngineVersion">The pinned engine version, such as <c>4.19.2</c>.</param>
/// <param name="Player">The player tag, such as <c>win-x64-shipping</c>.</param>
internal sealed record UnrealFixtureManifest(
    string EngineVersion,
    string Player)
{
    /// <summary>
    ///     Represents the name of the file next to the player.
    /// </summary>
    public const string FileName = "fixture.json";

    /// <summary>
    ///     Reads <see cref="FileName"/> from <paramref name="playerDirectory"/>.
    /// </summary>
    /// <param name="playerDirectory">The folder of the player.</param>
    /// <returns>
    ///     The manifest.
    /// </returns>
    /// <exception cref="FileNotFoundException">
    ///     The folder doesn't have the file.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     The file is the JSON <c>null</c>.
    /// </exception>
    /// <exception cref="JsonException">
    ///     The file isn't the JSON of a manifest.
    /// </exception>
    public static UnrealFixtureManifest Read(string playerDirectory)
    {
        string path = Path.Combine(playerDirectory, FileName);
        using var stream = File.OpenRead(path);

        return JsonSerializer.Deserialize(stream, UnrealFixtureManifestContext.Default.UnrealFixtureManifest)
            ?? throw new InvalidDataException(UnrealSR.FormatManifestEmpty(path));
    }

    /// <summary>
    ///     Writes <see cref="FileName"/> into <paramref name="playerDirectory"/>.
    /// </summary>
    /// <param name="playerDirectory">The folder of the player.</param>
    /// <exception cref="IOException">
    ///     The write fails.
    /// </exception>
    public void Write(string playerDirectory)
    {
        using var stream = File.Create(Path.Combine(playerDirectory, FileName));

        JsonSerializer.Serialize(stream, this, UnrealFixtureManifestContext.Default.UnrealFixtureManifest);
    }
}
