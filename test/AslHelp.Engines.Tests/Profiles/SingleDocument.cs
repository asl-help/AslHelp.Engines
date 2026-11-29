using AslHelp.Engines.Profiles;
using System;
using System.IO;
using System.Text.Json;

namespace AslHelp.Engines.Tests.Profiles;

/// <summary>
///     Reads 1 document through a catalog that has only that document, because a catalog is the only public way to read a document.
/// </summary>
internal static class SingleDocument
{
    /// <summary>
    ///     Reads <paramref name="json"/> with <paramref name="mapper"/> through a file and picks it for the first version it lists.
    /// </summary>
    /// <typeparam name="TProfile">The profile type of the mapper.</typeparam>
    /// <param name="json">The text of the document.</param>
    /// <param name="mapper">The mapper.</param>
    /// <returns>
    ///     The profile or the failure of the document without the path that the catalog puts in front of it.
    /// </returns>
    public static Result<TProfile> Read<TProfile>(string json, Func<ProfileReader, Result<TProfile>> mapper)
    {
        string path = Path.Combine(Path.GetTempPath(), $"document-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);

        try
        {
            ProfileCatalog<TProfile> catalog = new(mapper, FakeVersion.Parse);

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
        string? key = root.TryGetProperty("key", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : "x64";

        return new ProfileTarget(root.GetProperty("engine").GetString()!, FakeVersion.Parse(root.GetProperty("versions")[0].GetString()!)!, key);
    }
}

file sealed record DocumentError(
    string Text) : ResultError
{
    public override string Message => Text;
}
