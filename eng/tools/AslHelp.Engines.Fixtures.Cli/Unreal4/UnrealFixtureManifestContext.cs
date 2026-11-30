using System.Text.Json.Serialization;

namespace AslHelp.Engines.Fixtures.Cli.Unreal4;

/// <summary>
///     Serializes <see cref="UnrealFixtureManifest"/> with generated code, so the read and the write need no reflection.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true)]
[JsonSerializable(typeof(UnrealFixtureManifest))]
internal sealed partial class UnrealFixtureManifestContext : JsonSerializerContext;
