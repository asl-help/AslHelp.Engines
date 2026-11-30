using System;
using System.IO;

namespace AslHelp.Engines.Fixtures.Cli;

/// <summary>
///     Checks the free space on the drive of the output folder and measures and deletes the folders of installs.
/// </summary>
internal static class DiskSpace
{
    /// <summary>
    ///     Represents the folder of the downloaded installers under the output folder.
    /// </summary>
    public const string DownloadsFolder = "downloads";

    /// <summary>
    ///     Represents the folder of the installed engines under the output folder.
    /// </summary>
    public const string EnginesFolder = "engines";

    /// <summary>
    ///     Represents the free space that every build keeps on top of what its toolchain writes: 20 GiB.
    /// </summary>
    public const long MarginBytes = 20L << 30;

    private const long BytesPerGib = 1L << 30;

    /// <summary>
    ///     Reads the free space on the drive of <paramref name="directory"/>.
    /// </summary>
    /// <param name="directory">A folder on the drive, which doesn't have to exist.</param>
    /// <returns>
    ///     The free bytes.
    /// </returns>
    /// <exception cref="IOException">
    ///     The path doesn't start with a drive letter, such as a folder on a network share.
    /// </exception>
    public static long FreeBytes(string directory)
    {
        string root = Path.GetPathRoot(Path.GetFullPath(directory))!;

        // Refuse a share or a \\?\ path here, because DriveInfo throws ArgumentException with a message about its own parameter.
        if (root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new IOException(SR.FormatOutputNotOnDrive(directory));
        }

        return new DriveInfo(root).AvailableFreeSpace;
    }

    /// <summary>
    ///     Checks that the drive of <paramref name="outputDirectory"/> has <paramref name="neededBytes"/> free.
    /// </summary>
    /// <param name="outputDirectory">The output folder, which doesn't have to exist.</param>
    /// <param name="neededBytes">The bytes that the install and the build still write.</param>
    /// <param name="readFreeBytes">The function that reads the free bytes on the drive of a folder, like <see cref="FreeBytes"/>.</param>
    /// <exception cref="IOException">
    ///     The drive has less free space than <paramref name="neededBytes"/> or <paramref name="readFreeBytes"/> refuses the path,
    ///     like <see cref="FreeBytes"/> does for a path that doesn't start with a drive letter. The message of a short drive has the
    ///     drive, the free space and the needed space.
    /// </exception>
    public static void ThrowIfLow(string outputDirectory, long neededBytes, Func<string, long> readFreeBytes)
    {
        long free = readFreeBytes(outputDirectory);

        if (free >= neededBytes)
        {
            return;
        }

        string drive = Path.GetPathRoot(Path.GetFullPath(outputDirectory))!;

        // Round the free space down and the needed space up, so the numbers never look like enough.
        long freeGib = free / BytesPerGib;
        long neededGib = Math.DivRem(neededBytes, BytesPerGib, out long rest) + (rest > 0 ? 1 : 0);

        throw new IOException(SR.FormatSpaceLow(drive, freeGib, neededGib));
    }

    /// <summary>
    ///     Adds up the sizes of the files in <paramref name="path"/>.
    /// </summary>
    /// <param name="path">A file or a folder, which doesn't have to exist.</param>
    /// <returns>
    ///     The bytes of the file or of every file in the folder, 0 for a missing path.
    /// </returns>
    public static long SizeOf(string path)
    {
        FileInfo file = new(path);

        if (file.Exists)
        {
            return file.Length;
        }

        DirectoryInfo directory = new(path);

        if (!directory.Exists)
        {
            return 0;
        }

        long bytes = 0;

        foreach (var entry in directory.EnumerateFiles("*", FolderTree.Entries))
        {
            bytes += entry.Length;
        }

        return bytes;
    }

    /// <summary>
    ///     Gets the path of the manifest of <paramref name="engineDirectory"/>, next to the folder.
    /// </summary>
    /// <param name="engineDirectory">The engine folder, without a separator at its end.</param>
    /// <returns>
    ///     The path of the manifest.
    /// </returns>
    public static string ManifestPath(string engineDirectory)
    {
        return $"{engineDirectory}.manifest";
    }

    /// <summary>
    ///     Deletes an engine folder and its manifest, also when the folder has read-only files or folders.
    /// </summary>
    /// <param name="engineDirectory">The engine folder.</param>
    /// <exception cref="IOException">
    ///     A file is in use.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    ///     A file is in use or the user can't delete it.
    /// </exception>
    public static void Delete(string engineDirectory)
    {
        // Clear read-only first, also on the marker and the engine folder, because File.Delete and Directory.Delete refuse those.
        FolderTree.ClearReadOnly(engineDirectory);

        // Delete the marker before the rest, so a delete that stops halfway leaves an unfinished folder and half an engine never passes as installed.
        File.Delete(Path.Combine(engineDirectory, EngineMarker.FileName));

        Directory.Delete(engineDirectory, recursive: true);
        File.Delete(ManifestPath(engineDirectory));
    }
}
