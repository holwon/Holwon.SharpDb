namespace SharpDb.Core.Mcp;

/// <summary>
/// The answer of one Tool operation: either a payload to wrap as a successful result or a failure
/// message the client reads.
/// </summary>
/// <remarks>
/// A business failure is an answer rather than an exception (ADR 0010), so an operation can report
/// a specific sentence — a missing table, for instance — without throwing, while the shared
/// execution path still logs and wraps it like every other failure.
/// </remarks>
internal readonly struct ToolOutcome
{
    /// <summary>
    /// The value a successful call returns, which waits to be serialized.
    /// </summary>
    private readonly object? _payload;

    /// <summary>
    /// The message of a business failure, or <see langword="null"/> when the operation succeeded.
    /// </summary>
    private readonly string? _failureMessage;

    /// <summary>
    /// Creates an outcome from either a payload or a failure message.
    /// </summary>
    /// <param name="payload">The payload a successful call returns.</param>
    /// <param name="failureMessage">The message of a business failure.</param>
    private ToolOutcome(object? payload, string? failureMessage)
    {
        _payload = payload;
        _failureMessage = failureMessage;
    }

    /// <summary>
    /// Whether the operation ended in a business failure.
    /// </summary>
    internal bool IsFailure => _failureMessage is not null;

    /// <summary>
    /// The payload to wrap, when the operation succeeded.
    /// </summary>
    internal object? Payload => _payload;

    /// <summary>
    /// The message to report, when the operation failed.
    /// </summary>
    internal string? FailureMessage => _failureMessage;

    /// <summary>
    /// Reports a successful operation whose payload is wrapped by the execution path.
    /// </summary>
    /// <typeparam name="TPayload">The payload's type, which decides the JSON shape.</typeparam>
    /// <param name="payload">The value to serialize.</param>
    /// <returns>The successful outcome.</returns>
    internal static ToolOutcome Success<TPayload>(TPayload payload) => new(payload, null);

    /// <summary>
    /// Reports a business failure the caller can read.
    /// </summary>
    /// <param name="message">What went wrong, in words meant for the caller.</param>
    /// <returns>The failed outcome.</returns>
    internal static ToolOutcome Failure(string message) => new(null, message);
}
