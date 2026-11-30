namespace AslHelp.Engines.Measuring.Cli;

/// <summary>
///     Represents a failure of the measuring command line, with the message that the failure site formats from its resources.
/// </summary>
internal sealed record MeasureError : ResultError
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="MeasureError"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="cause">The error that led to this one or <see langword="null"/> for none.</param>
    public MeasureError(string message, ResultError? cause = null)
    {
        // Put the cause after the message, because a person reads what failed before why it failed.
        Message = cause is null ? message : $"{message} {cause.Message}";
    }

    /// <inheritdoc/>
    public override string Message { get; }
}
