using AslHelp.Engines.Fixtures.Unreal3;
using AslHelp.Engines.Measuring.Cli.Unreal3;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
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

    private static readonly string[] _globals = ["GNames", "GObjObjects", "GEngine", "GWorld"];

    // A measurer without its own globals loads the 4 built-in globals.
    [Test]
    public void LoadTargets_WithoutOwnTargets_UsesTheEmbeddedList()
    {
        UdkMeasurer measurer = new();

        measurer.LoadTargets().Unwrap();

        Assert.That(measurer.Targets, Has.Count.EqualTo(4));
    }

    // Globals given to the constructor replace the built-in list.
    [Test]
    public void LoadTargets_OwnTargets_ReplacesTheEmbeddedList()
    {
        UdkMeasurer measurer = new(ReadTargets(TargetsFile));

        measurer.LoadTargets().Unwrap();

        Assert.That(measurer.Targets, Does.ContainKey("Names"));
    }

    // A real player returns all 4 globals with at least 1 RVA each and 3 and the engine build that UDK.exe stamps as its engine version.
    [Test]
    public async Task MeasureAsync_RealPlayer_ReturnsEveryGlobalAndTheEngineBuild()
    {
        string? player = Environment.GetEnvironmentVariable(PlayerVariable);
        Assume.That(player is not null && Directory.Exists(player), $"Set {PlayerVariable} to a built player to run this test.");

        UdkMeasurer measurer = new();
        measurer.LoadTargets().Unwrap();

        var measurement = (await measurer.MeasureAsync(new PlayerFolder(player!, "x"), NullLogger.Instance, CancellationToken.None)).Unwrap();
        var stamp = FileVersionInfo.GetVersionInfo(Path.Combine(player!, UdkInstall.ServerPath));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(measurement.Globals.Keys, Is.EquivalentTo(_globals));
            Assert.That(measurement.EngineVersion, Is.EqualTo($"3.{stamp.FileBuildPart}"));
        }
    }

    private static IReadOnlyDictionary<string, UdkTarget> ReadTargets(string json)
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(json));

        return UdkTargets.Read(stream, "targets.example").Unwrap();
    }
}
