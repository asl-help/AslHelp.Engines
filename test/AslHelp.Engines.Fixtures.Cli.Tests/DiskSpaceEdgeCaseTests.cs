using AslHelp.Engines.Fixtures.Cli.Hosting;
using NUnit.Framework;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Engines.Fixtures.Cli.Tests;

public sealed class DiskSpaceEdgeCaseTests
{
    private const string Sha1 = "0000000000000000000000000000000000000001";

    private static readonly string _cmdPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");

    private string _engines = null!;
    private TestFolder _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TestFolder();
        _engines = Directory.CreateDirectory(Path.Combine(_folder.NewFolder(), DiskSpace.EnginesFolder)).FullName;
    }

    [TearDown]
    public void TearDown()
    {
        _folder.Delete();
    }

    // A read-only marker doesn't stop a delete, because every file of an engine gets its read-only flag cleared first.
    [Test]
    public void Delete_ReadOnlyMarker_DeletesTheFolder()
    {
        string engine = NewFinishedEngine("engine");
        File.SetAttributes(Path.Combine(engine, EngineMarker.FileName), FileAttributes.ReadOnly);

        DiskSpace.Delete(engine);

        Assert.That(engine, Does.Not.Exist);
    }

    // A read-only engine folder doesn't stop a delete, the same as a read-only folder inside it.
    [Test]
    public void Delete_ReadOnlyEngineFolder_DeletesTheFolder()
    {
        string engine = NewFinishedEngine("engine");
        File.SetAttributes(engine, FileAttributes.Directory | FileAttributes.ReadOnly);

        DiskSpace.Delete(engine);

        Assert.That(engine, Does.Not.Exist);
    }

    // A delete removes a junction inside the engine and leaves its target and the flags of the target's files as they were.
    [Test]
    [Platform("Win")]
    public async Task Delete_JunctionInTheEngine_KeepsTheTargetUnchanged()
    {
        string engine = NewFinishedEngine("engine");
        string target = _folder.NewFolder();
        string file = Path.Combine(target, "file.bin");
        await File.WriteAllTextAsync(file, "text");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        var info = ProcessRunner.NewStartInfo(_cmdPath, "/c", "mklink", "/J", Path.Combine(engine, "link"), target);
        await ProcessRunner.RunAsync(info, CancellationToken.None);

        DiskSpace.Delete(engine);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engine, Does.Not.Exist);
            Assert.That(file, Does.Exist);
            Assert.That(File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly), Is.True);
        }

        File.SetAttributes(file, FileAttributes.Normal);
    }

    // A read-only file past 260 chars goes with its folder, because the paths of an engine can pass that limit under a long output folder.
    [Test]
    public void Delete_ReadOnlyFilePast260Chars_DeletesTheFolder()
    {
        string engine = NewFinishedEngine("engine");
        string deep = engine;

        while (deep.Length <= 260)
        {
            deep = Path.Combine(deep, new string('a', 50));
        }

        _ = Directory.CreateDirectory(deep);
        string file = Path.Combine(deep, "file.bin");
        File.WriteAllText(file, "text");
        File.SetAttributes(file, FileAttributes.ReadOnly);

        DiskSpace.Delete(engine);

        Assert.That(engine, Does.Not.Exist);
    }

    // A folder with spaces, braces, brackets or chars outside ASCII goes like any other.
    [TestCase("a b")]
    [TestCase("a{0}b")]
    [TestCase("[x]%20&y")]
    [TestCase("ünï-日本語")]
    public void Delete_OddFolderName_DeletesTheFolder(string name)
    {
        string engine = NewFinishedEngine(name);

        DiskSpace.Delete(engine);

        Assert.That(engine, Does.Not.Exist);
    }

    // A root that starts with 2 backslashes fails with a message about the output folder, because DriveInfo only reads drive letters.
    [TestCase(@"\\server\share\engines")]
    [TestCase(@"\\?\C:\engines")]
    [Platform("Win")]
    public void FreeBytes_RootStartingWithTwoBackslashes_ThrowsWithThePath(string directory)
    {
        Assert.That(
            () => DiskSpace.FreeBytes(directory),
            Throws.InstanceOf<IOException>().With.Message.Contains(directory).And.Message.Contains("--output"));
    }

    private string NewFinishedEngine(string name)
    {
        string engine = Path.Combine(_engines, name);
        _ = Directory.CreateDirectory(engine);
        EngineMarker.Write(engine, Sha1);

        return engine;
    }
}
