using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace AslHelp.Engines.Fixtures.Cli.Transfer;

/// <summary>
///     Writes a line with the percent and the speed of a download or an upload each time it passes a step of 5 percent.
/// </summary>
/// <remarks>
///     The lines look like the lines of <c>install_engine.py</c>, such as <c>download: 45%, 61.4 MiB/s</c>, so every
///     toolchain shows its progress the same way. The speed is the mean since the line before. A report without a length
///     doesn't write a line.
/// </remarks>
/// <param name="output">The writer of the steps.</param>
/// <param name="format">The line with the percent at <c>{0}</c> and the speed at <c>{1}</c>, such as <see cref="SR.ProgressDownload"/>.</param>
internal sealed class ProgressLines(
    TextWriter output,
    string format) : IProgress<TransferProgress>
{
    private const double BytesPerMib = 1 << 20;
    private const int PercentStep = 5;

    private readonly CompositeFormat _format = CompositeFormat.Parse(format);

    private long _lineBytes;
    private int _lineStep = -1;
    private long _lineTimestamp;

    /// <inheritdoc/>
    public void Report(TransferProgress value)
    {
        if (value.Length is not { } length || length <= 0)
        {
            return;
        }

        // Start over when the bytes go back, as on the 2nd send of a PUT body after a retry, so the speed never goes below 0.
        if (value.Bytes < _lineBytes)
        {
            _lineStep = -1;
        }

        int percent = (int)(value.Bytes * 100 / length);
        int step = percent / PercentStep;

        if (step == _lineStep)
        {
            return;
        }

        // Start the speed at the 1st line, because a resumed download reports the bytes of the earlier run first.
        long now = Stopwatch.GetTimestamp();
        double seconds = _lineStep < 0 ? 0 : Stopwatch.GetElapsedTime(_lineTimestamp, now).TotalSeconds;
        double speed = seconds > 0 ? (value.Bytes - _lineBytes) / seconds / BytesPerMib : 0;

        _lineBytes = value.Bytes;
        _lineStep = step;
        _lineTimestamp = now;

        output.WriteLine(string.Format(CultureInfo.InvariantCulture, _format, percent, speed.ToString("0.0", CultureInfo.InvariantCulture)));
    }
}
