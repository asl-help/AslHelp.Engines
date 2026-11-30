using NUnit.Framework;
using System;
using System.IO;

namespace AslHelp.Engines.Fixtures.Cli.Tests;

public sealed class DiskSpaceTests
{
    // Equals the size of a finished engine of this file, which is only its marker.
    private const int EngineBytes = 40;
    private const long Gib = 1L << 30;
    private const string Sha1 = "0000000000000000000000000000000000000001";

    private string _engines = null!;
    private TestFolder _folder = null!;
    private string _root = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TestFolder();
        _root = _folder.NewFolder();
        _engines = Directory.CreateDirectory(Path.Combine(_root, DiskSpace.EnginesFolder)).FullName;
    }

    [TearDown]
    public void TearDown()
    {
        _folder.Delete();
    }

    // A drive with exactly the needed bytes free passes.
    [Test]
    public void ThrowIfLow_DriveWithTheNeededBytes_DoesNotThrow()
    {
        Assert.That(() => DiskSpace.ThrowIfLow(_root, 6 * Gib, _ => 6 * Gib), Throws.Nothing);
    }

    // A short drive fails with the drive and both numbers and deletes nothing. The free space rounds down and the needed space rounds up,
    // so the numbers never look like enough.
    [Test]
    public void ThrowIfLow_ShortDrive_ThrowsWithTheNumbersAndDeletesNothing()
    {
        string engine = NewFinishedEngine("engine");
        string installer = Path.Combine(_root, DiskSpace.DownloadsFolder, "installer.exe");
        TestFolder.WriteBytes(Path.GetDirectoryName(installer)!, "installer.exe", [1]);
        string drive = Path.GetPathRoot(_root)!;

        Assert.That(
            () => DiskSpace.ThrowIfLow(_root, (5 * Gib) + 1, _ => (5 * Gib) - 1),
            Throws.InstanceOf<IOException>().With.Message.StartsWith($"Drive {drive} has 4 GiB free and the build needs 6 GiB."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engine, Does.Exist);
            Assert.That(installer, Does.Exist);
        }
    }

    // A delete that stops halfway leaves a folder without a marker, because a marker on half an engine would pass as installed.
    [Test]
    public void Delete_FileInUse_RemovesTheMarkerFirst()
    {
        string other = NewFinishedEngine("other");
        string file = Path.Combine(other, "file.bin");

        using (File.Open(file, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.That(() => DiskSpace.Delete(other), Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        }

        Assert.That(EngineMarker.Read(other), Is.Null);
    }

    // An engine that goes takes its manifest along and the manifest of another engine stays, so a deleted engine doesn't leave a file behind.
    [Test]
    public void Delete_EngineWithManifest_DeletesThatManifestOnly()
    {
        string deleted = NewFinishedEngine("deleted");
        string kept = NewFinishedEngine("kept");
        File.WriteAllText(DiskSpace.ManifestPath(deleted), "text");
        File.WriteAllText(DiskSpace.ManifestPath(kept), "text");

        DiskSpace.Delete(deleted);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted, Does.Not.Exist);
            Assert.That(DiskSpace.ManifestPath(deleted), Does.Not.Exist);
            Assert.That(DiskSpace.ManifestPath(kept), Does.Exist);
        }
    }

    // Read-only and hidden files and read-only folders don't stop a delete, because Directory.Delete refuses them by itself.
    [Test]
    public void Delete_ReadOnlyFiles_AreDeleted()
    {
        string other = NewFinishedEngine("other");
        string readOnlyFolder = Path.Combine(other, "folder");
        _ = Directory.CreateDirectory(readOnlyFolder);
        string readOnlyFile = Path.Combine(readOnlyFolder, "file.bin");
        string hiddenFile = Path.Combine(other, "hidden.bin");
        File.WriteAllText(readOnlyFile, "text");
        File.WriteAllText(hiddenFile, "text");
        File.SetAttributes(readOnlyFile, FileAttributes.ReadOnly);
        File.SetAttributes(hiddenFile, FileAttributes.ReadOnly | FileAttributes.Hidden);
        File.SetAttributes(readOnlyFolder, FileAttributes.Directory | FileAttributes.ReadOnly);

        DiskSpace.Delete(other);

        Assert.That(other, Does.Not.Exist);
    }

    // A file in a subfolder and a hidden file count toward the size of an engine, because a resume keeps those too.
    [Test]
    public void SizeOf_FilesInSubfolderAndHidden_AddsUpEveryFile()
    {
        string engine = NewFinishedEngine("engine");
        string subfolder = Path.Combine(engine, "folder");
        _ = Directory.CreateDirectory(subfolder);
        File.WriteAllText(Path.Combine(subfolder, "file.bin"), "text");
        string hiddenFile = Path.Combine(engine, "hidden.bin");
        File.WriteAllText(hiddenFile, "text");
        File.SetAttributes(hiddenFile, FileAttributes.Hidden);

        Assert.That(DiskSpace.SizeOf(engine), Is.EqualTo(EngineBytes + 8));
    }

    // A folder that doesn't exist yet has 0 bytes, so a 1st install needs its whole size.
    [Test]
    public void SizeOf_MissingFolder_ReturnsZero()
    {
        Assert.That(DiskSpace.SizeOf(Path.Combine(_engines, "missing")), Is.Zero);
    }

    // A file counts with its own size, so an installer measures like a folder.
    [Test]
    public void SizeOf_File_ReturnsItsLength()
    {
        TestFolder.WriteBytes(_root, "file.exe", new byte[EngineBytes]);

        Assert.That(DiskSpace.SizeOf(Path.Combine(_root, "file.exe")), Is.EqualTo(EngineBytes));
    }

    // The free space comes from the drive, so a folder that doesn't exist yet reads too.
    [Test]
    public void FreeBytes_MissingFolder_ReadsItsDrive()
    {
        Assert.That(DiskSpace.FreeBytes(Path.Combine(_engines, "missing")), Is.Positive);
    }

    private string NewFinishedEngine(string name)
    {
        string engine = Path.Combine(_engines, name);
        _ = Directory.CreateDirectory(engine);
        EngineMarker.Write(engine, Sha1);

        return engine;
    }
}
