using AslHelp.Engines.Fixtures.Cli.Transfer;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace AslHelp.Engines.Fixtures.Cli.Tests.Transfer;

public sealed class ProgressLinesTests
{
    // A line goes out at the 1st report and each time the percent reaches the next step of 5, so a transfer writes at most 21 lines.
    [Test]
    public void Report_EveryChunk_WritesALineEachStepOf5Percent()
    {
        using StringWriter output = new();
        ProgressLines progress = new(output, SR.ProgressDownload);

        foreach (long bytes in new long[] { 0, 3, 5, 9, 10, 27, 100 })
        {
            progress.Report(new TransferProgress(bytes, 100));
        }

        string[] lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                lines.Select(line => line[..line.IndexOf(',', StringComparison.Ordinal)]),
                Is.EqualTo(["download: 0%", "download: 5%", "download: 10%", "download: 27%", "download: 100%"]));

            foreach (string line in lines)
            {
                Assert.That(line, Does.Match(@"^download: \d+%, \d+\.\d MiB/s$"));
            }
        }
    }

    // The 1st line of a resumed download shows the bytes of the earlier run and a speed of 0, because no time has passed yet.
    [Test]
    public void Report_ResumedTransfer_StartsWithTheEarlierBytesAtZeroSpeed()
    {
        using StringWriter output = new();
        ProgressLines progress = new(output, SR.ProgressUpload);

        progress.Report(new TransferProgress(40, 100));

        Assert.That(output.ToString(), Is.EqualTo($"upload: 40%, 0.0 MiB/s{Environment.NewLine}"));
    }

    // A report with fewer bytes than the line before starts over at a speed of 0, as on the 2nd send of a PUT body after a retry.
    [Test]
    public void Report_BytesGoBack_StartsOverAtZeroSpeed()
    {
        using StringWriter output = new();
        ProgressLines progress = new(output, SR.ProgressUpload);

        progress.Report(new TransferProgress(0, 100));
        progress.Report(new TransferProgress(100, 100));
        progress.Report(new TransferProgress(0, 100));

        Assert.That(output.ToString().Split(Environment.NewLine)[^2], Is.EqualTo("upload: 0%, 0.0 MiB/s"));
    }

    // A report without a length writes nothing, because a percent needs a length.
    [TestCase(null)]
    [TestCase(0L)]
    public void Report_NoLength_WritesNothing(long? length)
    {
        using StringWriter output = new();
        ProgressLines progress = new(output, SR.ProgressDownload);

        progress.Report(new TransferProgress(10, length));

        Assert.That(output.ToString(), Is.Empty);
    }
}
