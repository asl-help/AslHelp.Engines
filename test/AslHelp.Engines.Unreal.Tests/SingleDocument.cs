using AslHelp.Engines.Profiles;
using System;
using System.IO;
using System.Text.Json;

namespace AslHelp.Engines.Unreal.Tests;

/// <summary>
///     Reads 1 profile document through a catalog that has only that document, the way a consumer adds its own document.
/// </summary>
internal static class SingleDocument
{
    /// <summary>
    ///     Reads <paramref name="json"/> through a file and picks it for the first version it lists.
    /// </summary>
    /// <remarks>
    ///     Picks a document without a key for <c>win-x64-shipping</c>.
    /// </remarks>
    /// <param name="json">The text of the document.</param>
    /// <returns>
    ///     The profile or the failure of the document without the path that the catalog puts in front of it.
    /// </returns>
    public static Result<UnrealProfile> Read(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), $"profile-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);

        try
        {
            ProfileCatalog<UnrealProfile> catalog = new(UnrealProfile.Map, UnrealTarget.ParseVersion);

            if (catalog.AddFile(path).TryUnwrapErr(out var error))
            {
                return new DocumentError(error.Message.AsSpan($"Can't read the profile {path}. ".Length).ToString());
            }

            return catalog.Select(TargetOf(json), ProfileGuessHandling.Disallow).TryUnwrap(out var selection, out error) ? selection.Profile : error;
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Read the target from the document after the catalog took it, because then it has an engine and a version that parses.
    private static ProfileTarget TargetOf(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        string? key = root.TryGetProperty("key", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : "win-x64-shipping";
        var version = UnrealTarget.ParseVersion(root.GetProperty("versions")[0].GetString()!)!;

        return new ProfileTarget(root.GetProperty("engine").GetString()!, version, key);
    }
}

file sealed record DocumentError(
    string Text) : ResultError
{
    public override string Message => Text;
}
