using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace AslHelp.Engines.Fixtures.Cli.Formats;

/// <summary>
///     Packs folders into <c>.tar.zst</c> archives and unpacks them.
/// </summary>
internal static class Archive
{
    /// <summary>
    ///     Sets the zstd quality to 3, because engine builds are tens of GB and a higher quality is too slow.
    /// </summary>
    public const int ZstdQuality = 3;

    // TarFile throws its own IOException with COR_E_IO, such as for a path outside the folder.
    private const int COR_E_IO = unchecked((int)0x80131620);

    // Windows fails a file entry under the path of an earlier file with HRESULT_FROM_WIN32(ERROR_ALREADY_EXISTS) and a
    // symbolic link without the privilege with HRESULT_FROM_WIN32(ERROR_PRIVILEGE_NOT_HELD).
    private const int HRESULT_ALREADY_EXISTS = unchecked((int)0x800700B7);
    private const int HRESULT_PRIVILEGE_NOT_HELD = unchecked((int)0x80070522);

    private const int TarBlockSize = 512;

    /// <summary>
    ///     Packs every file and folder under <paramref name="sourceDirectory"/> into <paramref name="archivePath"/>.
    /// </summary>
    /// <remarks>
    ///     Entries are sorted by their relative path and keep the last write time from disk,
    ///     so the same folder packs to the same bytes.
    ///     Each folder comes right before what is in it, because the unpack only restores the time of a folder in that order.
    ///     Unix mode bits are not stored, so files unpacked on Linux or macOS lose their exec bit.
    ///     A file link is packed as a copy of its target.
    ///     Every zstd frame ends with a checksum of its content, so a damaged archive fails to unpack instead of writing wrong files.
    ///     The archive is written next to <paramref name="archivePath"/> first and then moved over it,
    ///     so a crash never leaves a half archive under the real name.
    /// </remarks>
    /// <param name="sourceDirectory">The folder to pack.</param>
    /// <param name="archivePath">The archive to write. An existing file is replaced and a missing folder is created.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="sourceDirectory"/> or <paramref name="archivePath"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="DirectoryNotFoundException">
    ///     <paramref name="sourceDirectory"/> does not exist.
    /// </exception>
    /// <exception cref="IOException">
    ///     A folder sits at <paramref name="archivePath"/>, <paramref name="sourceDirectory"/> has a folder link,
    ///     a file under <paramref name="sourceDirectory"/> cannot be read,
    ///     or the complete temp file cannot be moved over <paramref name="archivePath"/>.
    /// </exception>
    public static void Pack(string sourceDirectory, string archivePath)
    {
        ArgumentNullException.ThrowIfNull(sourceDirectory);
        ArgumentNullException.ThrowIfNull(archivePath);

        if (!Directory.Exists(sourceDirectory))
        {
            throw new DirectoryNotFoundException(SR.FormatPackFolderNotFound(sourceDirectory));
        }

        if (Directory.Exists(archivePath))
        {
            throw new IOException(SR.FormatArchivePathIsFolder(archivePath));
        }

        var entries = CollectEntries(sourceDirectory);
        string tempPath = Path.GetFullPath(archivePath + TempPaths.PartialSuffix);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(tempPath)!);

        try
        {
            WriteArchive(entries, tempPath);
        }
        catch
        {
            TempPaths.DeleteFileQuietly(tempPath);
            throw;
        }

        // Keep the complete temp file when the move fails, because packing tens of GB again takes long.
        try
        {
            File.Move(tempPath, archivePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException(SR.FormatArchiveNotReplaced(tempPath, archivePath), exception);
        }
    }

    /// <summary>
    ///     Unpacks <paramref name="archivePath"/> into <paramref name="destinationDirectory"/> and restores last write times.
    /// </summary>
    /// <remarks>
    ///     The archive is unpacked into a sibling temp folder first and then moved into place,
    ///     so a failed unpack leaves no partial destination.
    /// </remarks>
    /// <param name="archivePath">The archive to read.</param>
    /// <param name="destinationDirectory">The folder to create. It may exist if it is empty.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="archivePath"/> or <paramref name="destinationDirectory"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FileNotFoundException">
    ///     <paramref name="archivePath"/> does not exist.
    /// </exception>
    /// <exception cref="IOException">
    ///     <paramref name="destinationDirectory"/> is not empty or is a file,
    ///     or the complete temp folder cannot be moved to <paramref name="destinationDirectory"/>.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     The archive is cut short, its tar header is damaged, its zstd stream is damaged or its checksum does not match. An entry
    ///     that resolves outside <paramref name="destinationDirectory"/>, takes the path of an earlier entry, is a link that can't be
    ///     made or is a special file such as a fifo makes a damaged archive too. The message has <paramref name="archivePath"/> in it
    ///     and the inner exception has the reason.
    /// </exception>
    public static void Unpack(string archivePath, string destinationDirectory)
    {
        ArgumentNullException.ThrowIfNull(archivePath);
        ArgumentNullException.ThrowIfNull(destinationDirectory);

        // Trim a trailing separator, so the temp folder sits next to the destination and not inside it.
        string destination = Path.TrimEndingDirectorySeparator(destinationDirectory);

        if (File.Exists(destination))
        {
            throw new IOException(SR.FormatUnpackDestinationIsFile(destination));
        }

        bool destinationExists = Directory.Exists(destination);

        if (destinationExists && Directory.EnumerateFileSystemEntries(destination).Any())
        {
            throw new IOException(SR.FormatUnpackFolderNotEmpty(destination));
        }

        string tempDirectory = destination + TempPaths.PartialSuffix;

        // Delete a temp folder from a crashed run, so its files do not mix with this one's.
        if (Directory.Exists(tempDirectory))
        {
            Directory.Delete(tempDirectory, recursive: true);
        }

        _ = Directory.CreateDirectory(tempDirectory);

        try
        {
            ExtractArchive(archivePath, tempDirectory);
        }
        catch
        {
            TempPaths.DeleteFolderQuietly(tempDirectory);
            throw;
        }

        // Keep the complete temp folder when the move fails, because unpacking tens of GB again takes long.
        try
        {
            // Delete the empty destination first, because Directory.Move fails on an existing folder.
            if (destinationExists)
            {
                Directory.Delete(destination);
            }

            Directory.Move(tempDirectory, destination);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException(SR.FormatUnpackNotMoved(tempDirectory, destination), exception);
        }
    }

    /// <summary>
    ///     Lists every folder and file under <paramref name="sourceDirectory"/> in 1 pass, as its relative path with '/' separators.
    /// </summary>
    /// <param name="sourceDirectory">The folder to list.</param>
    /// <returns>
    ///     The entries, sorted ordinally by relative path. A folder path ends in '/'.
    /// </returns>
    /// <exception cref="IOException">
    ///     A folder under <paramref name="sourceDirectory"/> is a link.
    /// </exception>
    private static List<(string Name, FileSystemInfo Info)> CollectEntries(string sourceDirectory)
    {
        // Skip no attributes and fail on unreadable folders, so hidden and system files are packed too.
        EnumerationOptions options = new()
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
        };

        List<(string Name, FileSystemInfo Info)> entries = [];

        foreach (var info in new DirectoryInfo(sourceDirectory).EnumerateFileSystemInfos("*", options))
        {
            string name = Path.GetRelativePath(sourceDirectory, info.FullName).Replace(Path.DirectorySeparatorChar, '/');

            if (info is DirectoryInfo)
            {
                // Refuse folder links before the enumeration recurses into them, because a link to a parent loops forever.
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    throw new IOException(SR.FormatPackFolderIsLink(info.FullName));
                }

                name += "/";
            }

            entries.Add((name, info));
        }

        // Sort ordinally, so the order does not depend on the file system or the culture.
        entries.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));

        return entries;
    }

    /// <summary>
    ///     Writes <paramref name="entries"/> as a zstd-compressed PAX tar to <paramref name="archivePath"/>.
    /// </summary>
    /// <param name="entries">The sorted entries. A folder name ends in '/'.</param>
    /// <param name="archivePath">The file to write.</param>
    private static void WriteArchive(List<(string Name, FileSystemInfo Info)> entries, string archivePath)
    {
        using FileStream file = new(archivePath, FileMode.Create, FileAccess.Write, FileShare.None);

        // Add a content checksum to every frame, because a flipped byte in a raw block would otherwise unpack into a wrong file with no error.
        ZstandardCompressionOptions options = new() { AppendChecksum = true, Quality = ZstdQuality };
        using ZstandardStream compression = new(file, options, leaveOpen: false);

        using (TarWriter writer = new(compression, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach ((string name, var info) in entries)
            {
                WriteEntry(writer, name, info);
            }
        }

        // Write the 2 zero blocks that end a tar for an empty folder, because TarWriter writes them only after an entry.
        if (entries.Count == 0)
        {
            compression.Write(new byte[2 * TarBlockSize]);
        }
    }

    /// <summary>
    ///     Writes the file or folder <paramref name="info"/> to <paramref name="writer"/> as <paramref name="name"/> with its last write time.
    /// </summary>
    /// <param name="writer">The tar writer.</param>
    /// <param name="name">The entry name. A folder name ends in '/'.</param>
    /// <param name="info">The file or folder from the enumeration, with its last write time already read.</param>
    private static void WriteEntry(TarWriter writer, string name, FileSystemInfo info)
    {
        if (info is DirectoryInfo)
        {
            PaxTarEntry folderEntry = new(TarEntryType.Directory, name)
            {
                ModificationTime = info.LastWriteTimeUtc,
            };

            writer.WriteEntry(folderEntry);
            return;
        }

        // Open the file as a stream, so the writer copies it in chunks instead of reading it whole.
        using FileStream file = new(info.FullName, new FileStreamOptions { Options = FileOptions.SequentialScan });

        PaxTarEntry fileEntry = new(TarEntryType.RegularFile, name)
        {
            ModificationTime = info.LastWriteTimeUtc,
            DataStream = file,
        };

        writer.WriteEntry(fileEntry);
    }

    /// <summary>
    ///     Extracts every entry of <paramref name="archivePath"/> into <paramref name="rootDirectory"/>.
    /// </summary>
    /// <param name="archivePath">The archive to read.</param>
    /// <param name="rootDirectory">The existing, empty folder to extract into.</param>
    /// <exception cref="InvalidDataException">
    ///     The archive is cut short, its tar header or zstd stream is damaged, its checksum does not match or it has an entry
    ///     that <see cref="IsRefusedEntry"/> counts.
    /// </exception>
    private static void ExtractArchive(string archivePath, string rootDirectory)
    {
        using FileStream file = new(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);

        try
        {
            using ZstandardStream decompression = new(file, CompressionMode.Decompress);
            TarFile.ExtractToDirectory(decompression, rootDirectory, overwriteFiles: false);

            // Read the stream to its end, because the decoder checks the checksum only at the end of the frame and the tar
            // reader stops at the end mark.
            decompression.CopyTo(Stream.Null);
        }
        catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException || IsRefusedEntry(exception))
        {
            throw new InvalidDataException(SR.FormatArchiveDamaged(archivePath), exception);
        }
    }

    /// <summary>
    ///     Checks whether <paramref name="exception"/> comes from an entry that the extraction refuses and not from the disk.
    /// </summary>
    /// <remarks>
    ///     <see cref="TarFile"/> refuses a path outside the folder, a link target outside it and a path that an earlier entry
    ///     took. Windows refuses a fifo, a device and a symbolic link without the privilege. A hard link can point at an entry
    ///     the archive doesn't have. <see cref="Pack"/> writes none of them, so a store copy with one is damaged.
    /// </remarks>
    /// <param name="exception">The exception of the extraction.</param>
    /// <returns>
    ///     <see langword="true"/> for a refused entry and <see langword="false"/> for a failure such as a full disk.
    /// </returns>
    private static bool IsRefusedEntry(Exception exception)
    {
        return exception switch
        {
            InvalidOperationException or FileNotFoundException or DirectoryNotFoundException => true,
            IOException io => io.HResult is COR_E_IO or HRESULT_ALREADY_EXISTS or HRESULT_PRIVILEGE_NOT_HELD,
            _ => false,
        };
    }
}
