using AslHelp.Engines.Profiles;
using System;
using System.IO;

namespace AslHelp.Engines.Tests.Profiles;

/// <summary>
///     Writes profile documents to files in a temporary folder of its own, because a catalog only reads files and embedded resources.
/// </summary>
internal sealed class DocumentFiles : IDisposable
{
    private int _count;

    /// <summary>
    ///     Initializes a new instance of the <see cref="DocumentFiles"/> class and creates its folder.
    /// </summary>
    public DocumentFiles()
    {
        Folder = Path.Combine(Path.GetTempPath(), $"documents-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(Folder);
    }

    /// <summary>
    ///     Gets the path of the folder.
    /// </summary>
    public string Folder { get; }

    /// <summary>
    ///     Adds each document to <paramref name="catalog"/> through a file of its own, in the order of <paramref name="documents"/>.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <param name="documents">The documents.</param>
    /// <returns>
    ///     The path of each file, which is the source of its document.
    /// </returns>
    public string[] Add(ProfileCatalog<FakeProfile> catalog, params string[] documents)
    {
        string[] paths = new string[documents.Length];

        for (int i = 0; i < documents.Length; i++)
        {
            paths[i] = Write(documents[i]);
            catalog.AddFile(paths[i]).Unwrap();
        }

        return paths;
    }

    /// <summary>
    ///     Deletes the folder with its files.
    /// </summary>
    public void Dispose()
    {
        Directory.Delete(Folder, recursive: true);
    }

    /// <summary>
    ///     Writes <paramref name="document"/> to a new file.
    /// </summary>
    /// <param name="document">The text of the document.</param>
    /// <returns>
    ///     The path of the file.
    /// </returns>
    public string Write(string document)
    {
        string path = Path.Combine(Folder, $"document-{_count++}.json");
        File.WriteAllText(path, document);

        return path;
    }
}
