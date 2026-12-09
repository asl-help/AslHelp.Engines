using AslHelp.Engines.Measuring.Cli.Tests.Routes;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Engines.Measuring.Cli.Tests;

public sealed class CommandLineRoutesTests
{
    private const string First = "engine-1.0-0123456789abcdef";
    private const uint GlobalRva = 0x2000;
    private const string Second = "engine-2.0-fedcba9876543210";

    private static readonly string[] _strictAndRegister = ["strict", "register"];

    private StringWriter _error = null!;
    private TestFolder _folder = null!;
    private StringWriter _output = null!;
    private string _report = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TestFolder();
        _output = new StringWriter();
        _error = new StringWriter();
        _report = Path.Combine(_folder.Root, "report.json");
    }

    [TearDown]
    public void TearDown()
    {
        _output.Dispose();
        _error.Dispose();
        _folder.Delete();
    }

    // A route that covers part of a group logs its count out of the group and the other versions in full.
    [Test]
    public async Task RunAsync_PartlyCoveredGlobal_LogsTheRouteAndTheUncovered()
    {
        int code = await RunAsync(
            (First, new CodeBuilder(false).Fillers(3).MovEcx(GlobalRva).Ret()),
            (Second, new CodeBuilder(false).Fillers(1)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.Zero, _error.ToString());
            Assert.That(_output.ToString(), Does.Contain("Global: forward FC FC FC 8B 0D ???????? C3, offset 5, tier strict, versions 1/2"));
            Assert.That(_output.ToString(), Does.Contain("Global: uncovered [2.0]"));
            Assert.That(_output.ToString(), Does.Not.Contain("no route"));
        }
    }

    // The search result stays readable in the raw file, with the question marks unescaped and no executable path.
    [Test]
    public async Task RunAsync_RawReport_HasThePlainSignatureAndNoExecutablePath()
    {
        int code = await RunAsync((First, new CodeBuilder(false).Fillers(3).MovEcx(GlobalRva).Ret()));

        string report = await File.ReadAllTextAsync(_report);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.Zero, _error.ToString());
            Assert.That(report, Does.Contain("\"forward\": \"FC FC FC 8B 0D ???????? C3\""));
            Assert.That(report, Does.Not.Contain("file.bin"));
            Assert.That(report, Does.Not.Contain("executablePath"));
        }
    }

    // A corrupt executable leaves 1 version uncovered and the report still comes out, because the players took minutes to run.
    [Test]
    public async Task RunAsync_CorruptExecutable_StillWritesTheReport()
    {
        int code = await RunAsync(
            (First, new CodeBuilder(false).Fillers(3).MovEcx(GlobalRva).Ret()),
            (Second, new CodeBuilder(false, rva: 0x8000_0000).Fillers(3).MovEcx(GlobalRva).Ret()));

        Assert.That(File.Exists(_report), Is.True, _error.ToString());

        using var report = JsonDocument.Parse(await File.ReadAllTextAsync(_report));
        var global = report.RootElement.GetProperty("groups")[0].GetProperty("routes").GetProperty("Global");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.Zero, _error.ToString());
            Assert.That(global.GetProperty("routes").GetArrayLength(), Is.EqualTo(1));
            Assert.That(global.GetProperty("uncovered").TryGetProperty("2.0", out _), Is.True);
        }
    }

    // The duration line keeps its period under a culture with a decimal comma, because the log has 1 format on every machine.
    [Test]
    [SetCulture("de-DE")]
    public async Task RunAsync_CultureWithDecimalComma_LogsTheDurationWithAPeriod()
    {
        _ = await RunAsync((First, new CodeBuilder(false).Fillers(3).MovEcx(GlobalRva).Ret()));

        Assert.That(_output.ToString(), Does.Match(@"routes \(\d+\.\d s\)"));
    }

    // Each group counts its versions in its own route lines.
    [Test]
    public async Task RunAsync_TwoGroups_CountsVersionsPerGroup()
    {
        string first = Executable(First, new CodeBuilder(false).Fillers(3).MovEcx(GlobalRva).Ret());
        string second = Executable(Second, new CodeBuilder(false).Fillers(3).MovEcx(GlobalRva).Ret());

        int code = await CommandLine.RunAsync(
            ["engine", _folder.Root, "--targets", "targets.json", "--output", _report],
            _output,
            _error,
            [
                new ScriptedMeasurer(directory =>
                {
                    bool isFirst = directory.EndsWith(First, StringComparison.Ordinal);

                    return new PlayerMeasurement(
                        new Dictionary<string, IReadOnlyList<uint>> { ["Global"] = [GlobalRva] },
                        new Dictionary<string, int> { ["Type.Member"] = isFirst ? 0x28 : 0x2C },
                        new Dictionary<string, string>(),
                        isFirst ? first : second);
                }),
            ],
            new WriterLogger(_output, _error));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.Zero, _error.ToString());
            Assert.That(_output.ToString().Split("versions 1/1"), Has.Length.EqualTo(3));
        }
    }

    // 2.0 hides its load behind the opcode of a 5-byte move, so the search only finds a route for it at the register tier.
    // Each route line shows its tier and the lines after the groups count every tier, also the tiers without a route.
    [Test]
    public async Task RunAsync_StrictAndRegisterRoutes_LogsTheTierOfEachRouteAndCountsEveryTier()
    {
        int code = await RunAsync(
            (First, new CodeBuilder(false).MovEcx(GlobalRva).Fillers(4).Ret()),
            (Second, new CodeBuilder(false).Raw(0xB8).MovEdx(GlobalRva).Fillers(4).Ret()));

        string log = _output.ToString();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.Zero, _error.ToString());
            Assert.That(log, Does.Contain("Global: forward 8B 0D ???????? FC FC FC FC, offset 2, tier strict, versions 1/2"));
            Assert.That(log, Does.Contain("Global: forward 8B ?? ???????? FC FC FC FC C3, offset 2, tier register, versions 1/2"));
            Assert.That(log, Does.Contain("tier strict: routes 1, versions 1"));
            Assert.That(log, Does.Contain("tier prefix: routes 0, versions 0"));
            Assert.That(log, Does.Contain("tier nibble: routes 0, versions 0"));
            Assert.That(log, Does.Contain("tier register: routes 1, versions 1"));
        }
    }

    // The report lists the tier of each route too, so a run can be counted without its log.
    [Test]
    public async Task RunAsync_StrictAndRegisterRoutes_WritesTheTierOfEachRoute()
    {
        int code = await RunAsync(
            (First, new CodeBuilder(false).MovEcx(GlobalRva).Fillers(4).Ret()),
            (Second, new CodeBuilder(false).Raw(0xB8).MovEdx(GlobalRva).Fillers(4).Ret()));

        using var report = JsonDocument.Parse(await File.ReadAllTextAsync(_report));
        var routes = report.RootElement.GetProperty("groups")[0].GetProperty("routes").GetProperty("Global").GetProperty("routes");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.Zero, _error.ToString());
            Assert.That(routes.EnumerateArray().Select(static route => route.GetProperty("tier").GetString()), Is.EqualTo(_strictAndRegister));
        }
    }

    // 2 globals that both versions load get 2 routes over the same 2 versions, so the tier line counts each version once.
    [Test]
    public async Task RunAsync_TwoRoutesOverTheSameVersions_CountsEachVersionOnce()
    {
        const uint OtherRva = 0x3000;
        var builder = new CodeBuilder(false).Fillers(3).MovEcx(GlobalRva).Ret().Fillers(3).MovEdx(OtherRva).Ret();
        string first = Executable(First, builder);
        string second = Executable(Second, builder);

        int code = await CommandLine.RunAsync(
            ["engine", _folder.Root, "--targets", "targets.json", "--output", _report],
            _output,
            _error,
            [
                new ScriptedMeasurer(directory => new PlayerMeasurement(
                    new Dictionary<string, IReadOnlyList<uint>> { ["Global"] = [GlobalRva], ["Other"] = [OtherRva] },
                    new Dictionary<string, int> { ["Type.Member"] = 0x28 },
                    new Dictionary<string, string>(),
                    directory.EndsWith(First, StringComparison.Ordinal) ? first : second)),
            ],
            new WriterLogger(_output, _error));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.Zero, _error.ToString());
            Assert.That(_output.ToString().Split("versions 2/2"), Has.Length.EqualTo(3));
            Assert.That(_output.ToString(), Does.Contain("tier strict: routes 2, versions 2"));
        }
    }

    private Task<int> RunAsync(params (string Folder, CodeBuilder Builder)[] players)
    {
        Dictionary<string, string> paths = [with(StringComparer.Ordinal)];

        foreach ((string folder, var builder) in players)
        {
            paths[folder] = Executable(folder, builder);
        }

        return CommandLine.RunAsync(
            ["engine", _folder.Root, "--targets", "targets.json", "--output", _report],
            _output,
            _error,
            [
                new ScriptedMeasurer(directory => new PlayerMeasurement(
                    new Dictionary<string, IReadOnlyList<uint>> { ["Global"] = [GlobalRva] },
                    new Dictionary<string, int> { ["Type.Member"] = 0x28 },
                    new Dictionary<string, string>(),
                    paths[Path.GetFileName(directory)])),
            ],
            new WriterLogger(_output, _error));
    }

    private string Executable(string folder, CodeBuilder builder)
    {
        string directory = Path.Combine(_folder.Root, folder);
        _ = Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "file.bin");
        CodeBuilder.WritePe(path, builder.Build());

        return path;
    }
}
