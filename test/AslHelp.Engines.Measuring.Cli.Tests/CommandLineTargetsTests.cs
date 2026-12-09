using AslHelp.Engines.Measuring.Cli.Unreal3;
using AslHelp.Engines.Measuring.Cli.Unreal4;
using NUnit.Framework;
using System.IO;
using System.Threading.Tasks;

namespace AslHelp.Engines.Measuring.Cli.Tests;

public sealed class CommandLineTargetsTests
{
    private const string Player = "engine-1.0-0123456789abcdef";

    private StringWriter _error = null!;
    private TestFolder _folder = null!;
    private StringWriter _output = null!;
    private string _report = null!;
    private string _targets = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TestFolder();
        _output = new StringWriter();
        _error = new StringWriter();
        _report = Path.Combine(_folder.Root, "report.json");
        _targets = Path.Combine(_folder.Root, "targets.json");
        _ = Directory.CreateDirectory(Path.Combine(_folder.Root, Player));
    }

    [TearDown]
    public void TearDown()
    {
        _output.Dispose();
        _error.Dispose();
        _folder.Delete();
    }

    // The command line hands the measurer a relative path as typed and doesn't make it absolute.
    [Test]
    public async Task RunAsync_Targets_PassesThePathToTheMeasurer()
    {
        FakeMeasurer measurer = new();

        int code = await RunAsync([measurer], "engine", "--targets", "targets.json");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.Zero, _error.ToString());
            Assert.That(measurer.TargetsPath, Is.EqualTo("targets.json"));
        }
    }

    // A run without the targets file fails with the parse error of the option and the exit code of a run without the report file.
    [Test]
    public async Task RunAsync_WithoutTargets_FailsAsAMissingRequiredOption()
    {
        FakeMeasurer measurer = new();
        using StringWriter withoutOutputError = new();

        int code = await RunAsync([measurer], "engine");
        int withoutOutputCode = await CommandLine.RunAsync(
            ["engine", _folder.Root, "--targets", _targets],
            _output,
            withoutOutputError,
            [measurer],
            new WriterLogger(_output, _error));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.Not.Zero.And.EqualTo(withoutOutputCode));
            Assert.That(_error.ToString(), Does.Contain("--targets"));
            Assert.That(measurer.TargetsPath, Is.Null);
            Assert.That(measurer.Measured, Is.Zero);
            Assert.That(File.Exists(_report), Is.False);
        }
    }

    // A file that doesn't exist fails the command of each engine with the message of the reader and the path.
    [TestCase("unreal3")]
    [TestCase("unreal4")]
    public async Task RunAsync_MissingTargetsFile_FailsWithTheReaderMessage(string engine)
    {
        int code = await RunAsync([new UdkMeasurer(), new UnrealMeasurer()], engine, "--targets", _targets);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.EqualTo(1));
            Assert.That(_error.ToString(), Does.Contain(SR.FormatFileUnreadable(_targets, "")));
            Assert.That(File.Exists(_report), Is.False);
        }
    }

    // A file that isn't valid JSON fails the command of each engine with the message of the reader and the path.
    [TestCase("unreal3")]
    [TestCase("unreal4")]
    public async Task RunAsync_MalformedTargetsFile_FailsWithTheReaderMessage(string engine)
    {
        await File.WriteAllTextAsync(_targets, "{");

        int code = await RunAsync([new UdkMeasurer(), new UnrealMeasurer()], engine, "--targets", _targets);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.EqualTo(1));
            Assert.That(_error.ToString(), Does.Contain(SR.FormatTargetsInvalid(_targets, "")));
            Assert.That(File.Exists(_report), Is.False);
        }
    }

    // A file without any target fails the command of each engine with the message of the reader.
    [TestCase("unreal3")]
    [TestCase("unreal4")]
    public async Task RunAsync_EmptyTargetsFile_FailsWithTheReaderMessage(string engine)
    {
        await File.WriteAllTextAsync(_targets, "{}");

        int code = await RunAsync([new UdkMeasurer(), new UnrealMeasurer()], engine, "--targets", _targets);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.EqualTo(1));
            Assert.That(_error.ToString(), Does.Contain(SR.FormatTargetsEmpty(_targets)));
            Assert.That(File.Exists(_report), Is.False);
        }
    }

    private Task<int> RunAsync(IEngineMeasurer[] measurers, string engine, params string[] options)
    {
        return CommandLine.RunAsync(
            [engine, _folder.Root, "--output", _report, .. options],
            _output,
            _error,
            measurers,
            new WriterLogger(_output, _error));
    }
}
