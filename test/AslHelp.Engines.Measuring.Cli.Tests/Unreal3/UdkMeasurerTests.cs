using AslHelp.Engines.Fixtures.Unreal3;
using AslHelp.Engines.Measuring.Cli.Unreal3;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Engines.Measuring.Cli.Tests.Unreal3;

public sealed class UdkMeasurerTests
{
    private const string PlayerVariable = "FIXTURES_UDK_PLAYER";
    private const string TargetsFile = """
        {
          "Names": { "$type": "nameArray", "firstNames": ["A", "B"] },
          "Objects": { "$type": "objectArray" }
        }
        """;

    private static readonly string[] _fileGlobals = ["Names", "Objects"];
    private static readonly string[] _globals = ["GNames", "GObjObjects", "GEngine", "GWorld"];

    private TestFolder _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TestFolder();
    }

    [TearDown]
    public void TearDown()
    {
        _folder.Delete();
    }

    // The measurer finds exactly the globals of the file it reads.
    [Test]
    public void LoadTargets_TargetsFile_UsesItsGlobals()
    {
        string targets = Path.Combine(_folder.Root, "targets.json");
        File.WriteAllText(targets, TargetsFile);
        UdkMeasurer measurer = new();

        measurer.LoadTargets(targets).Unwrap();

        Assert.That(measurer.Targets.Keys, Is.EquivalentTo(_fileGlobals));
    }

    // A real player returns all 4 globals with at least 1 RVA each and 3 and the engine build that UDK.exe stamps as its engine version.
    [Test]
    public async Task MeasureAsync_RealPlayer_ReturnsEveryGlobalAndTheEngineBuild()
    {
        string? player = Environment.GetEnvironmentVariable(PlayerVariable);
        Assume.That(player is not null && Directory.Exists(player), $"Set {PlayerVariable} to a built player to run this test.");

        UdkMeasurer measurer = new();
        measurer.LoadTargets(TestTargets.Unreal3).Unwrap();

        var measurement = (await measurer.MeasureAsync(new PlayerFolder(player!, "x"), NullLogger.Instance, CancellationToken.None)).Unwrap();
        var stamp = FileVersionInfo.GetVersionInfo(Path.Combine(player!, UdkInstall.ServerPath));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(measurement.Globals.Keys, Is.EquivalentTo(_globals));
            Assert.That(measurement.EngineVersion, Is.EqualTo($"3.{stamp.FileBuildPart}"));
        }
    }
}
