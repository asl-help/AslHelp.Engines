using AslHelp.Logging;
using System.Collections.Generic;

namespace AslHelp.Engines.Unreal.Tests;

/// <summary>
///     Keeps the text of each line, so a test can check what a reader wrote to its logger.
/// </summary>
internal sealed class LineSink : ILogSink
{
    /// <summary>
    ///     Gets the text of each line in the order of the writes.
    /// </summary>
    public List<string> Lines { get; } = [];

    /// <inheritdoc/>
    public LogLevel MinimumLevel => LogLevel.Trace;

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    /// <inheritdoc/>
    public void Write(in LogEvent logEvent)
    {
        Lines.Add(logEvent.Message);
    }
}
