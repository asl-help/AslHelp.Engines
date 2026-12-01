using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Engines.Measuring.Cli.Profiles;

/// <summary>
///     Writes the profile documents of a report.
/// </summary>
internal static class ProfileDocuments
{
    /// <summary>
    ///     Writes 1 document per group of <paramref name="report"/> into <paramref name="directory"/>.
    /// </summary>
    /// <param name="report">The report with the engine versions of its players and the routes of its groups.</param>
    /// <param name="directory">The folder for the documents, which must exist.</param>
    /// <param name="cancellationToken">The token that stops the writes.</param>
    /// <returns>
    ///     The number of documents written or the error for 2 groups with the same file name, 2 documents of 1 key that list 1 version
    ///     or 2 routes with the same name. It doesn't write any document in that case.
    /// </returns>
    /// <exception cref="IOException">
    ///     A document can't be written.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    ///     <paramref name="cancellationToken"/> was canceled.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    ///     A document can't be written.
    /// </exception>
    public static async Task<Result<int>> WriteAsync(MeasureReport report, string directory, CancellationToken cancellationToken)
    {
        Dictionary<string, string> engineVersions = [with(StringComparer.Ordinal)];

        foreach (var row in report.Players)
        {
            if (row.EngineVersion is { } engineVersion)
            {
                engineVersions[row.Version] = engineVersion;
            }
        }

        // Compare without case, because Windows treats a.json and A.json as 1 file.
        Dictionary<string, ProfileDocument> documents = [with(StringComparer.OrdinalIgnoreCase)];

        foreach (var group in report.Groups)
        {
            if (!ProfileDocument.Create(report.Engine, group, engineVersions).TryUnwrap(out var document, out var error))
            {
                return error;
            }

            if (!documents.TryAdd(document.FileName, document))
            {
                return new MeasureError(SR.FormatProfileSameFileName(document.FileName, NamesOf(documents[document.FileName]), NamesOf(document)));
            }
        }

        // Refuse 2 documents of 1 key that list 1 version, because the library would pick 1 of them for the games of both.
        Dictionary<(string? Key, string Version), ProfileDocument> listed = [];

        foreach (var document in documents.Values)
        {
            foreach (string version in document.Versions)
            {
                if (!listed.TryAdd((document.Key, version), document))
                {
                    return new MeasureError(SR.FormatProfileSameVersion(version, NamesOf(listed[(document.Key, version)]), NamesOf(document)));
                }
            }
        }

        foreach ((string fileName, var document) in documents)
        {
            string json = JsonSerializer.Serialize(document, ProfileDocumentContext.Default.ProfileDocument);
            await File.WriteAllTextAsync(Path.Combine(directory, fileName), json, cancellationToken).ConfigureAwait(false);
        }

        return documents.Count;
    }

    // Name a group by its releases when it has them, because the file name takes the 1st release.
    private static string NamesOf(ProfileDocument document)
    {
        return string.Join(", ", document.Releases ?? document.Versions);
    }
}
