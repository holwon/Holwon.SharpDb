using System.Data.Common;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using SharpDb.Abstractions;
using SharpDb.Core.Configuration;
using SharpDb.Core.Execution;

namespace SharpDb.Core.Mcp;

/// <summary>
/// Runs one Tool call the way every Tool must: opens and disposes its connection, translates the
/// failures a database or Driver reports, logs a refusal or failure as a warning, and wraps the
/// payload in the result the client receives.
/// </summary>
/// <remarks>
/// The four Tools share this module so every one of them reports a business failure the same way:
/// as a failed <see cref="CallToolResult"/> the caller can read, rather than an exception the SDK
/// would flatten into a generic sentence (ADR 0010).
/// <para>
/// The connection is opened for one call and disposed with it, so calls neither share state nor
/// depend on one another (ADR 0003).
/// </para>
/// </remarks>
internal sealed class ToolExecution
{
    /// <summary>
    /// The Provider that opens the connection and serves the introspection.
    /// </summary>
    private readonly IDatabaseProvider _provider;

    /// <summary>
    /// The connection string every call connects with, proven present by construction.
    /// </summary>
    private readonly string _connectionString;

    /// <summary>
    /// Where a call's statement and any failure are recorded.
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// Creates the execution path the Tools hand every call to.
    /// </summary>
    /// <param name="provider">The Provider serving the database this process is bound to.</param>
    /// <param name="options">The configuration read at startup.</param>
    /// <param name="logger">Where a call's failure is recorded.</param>
    /// <exception cref="InvalidOperationException">
    /// The configuration carries no connection string, which means the Tools were wired ahead of the
    /// startup check that guarantees one (ADR 0007).
    /// </exception>
    internal ToolExecution(IDatabaseProvider provider, SharpDbOptions options, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _provider = provider;
        _connectionString = ToolConnectionString.Required(options);
        _logger = logger;
    }

    /// <summary>
    /// Reports a refusal decided before a connection opens, such as the Guard refusing a statement
    /// or an unbound placeholder.
    /// </summary>
    /// <param name="toolName">The client-facing name of the Tool that refused the call.</param>
    /// <param name="reason">What was refused, in words meant for the caller.</param>
    /// <returns>The failed result, already logged.</returns>
    /// <remarks>
    /// The refusal uses the same failure path as a failure that happens later, so it is logged and
    /// wrapped identically — and because it is called before <see cref="RunAsync"/>, the database
    /// is never reached (ADR 0002).
    /// </remarks>
    internal CallToolResult Reject(string toolName, string reason) => Failed(toolName, reason);

    /// <summary>
    /// Opens one connection, runs the operation, and reports its outcome.
    /// </summary>
    /// <param name="toolName">The client-facing name of the Tool being run.</param>
    /// <param name="operation">Builds the payload from the connection, or a business failure.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="statement">
    /// The statement to record before connecting, or <see langword="null"/> when the Tool runs no
    /// caller statement.
    /// </param>
    /// <returns>The successful result, or a failure the client can read.</returns>
    /// <remarks>
    /// A database that cannot be reached, a statement it refuses, a Driver reporting a problem as
    /// <see cref="InvalidOperationException"/>, and a statement that outlives its timeout are all
    /// reported as failed results rather than as exceptions, because the SDK would replace any
    /// exception's message with a generic sentence and the caller would never learn what to change
    /// (ADR 0010). An <see cref="ObjectDisposedException"/> is excluded: it means this server
    /// disposed something too early, which is a defect here rather than an answer about the caller.
    /// </remarks>
    internal async Task<CallToolResult> RunAsync(
        string toolName,
        Func<DbConnection, CancellationToken, Task<ToolOutcome>> operation,
        CancellationToken cancellationToken,
        string? statement = null)
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (statement is not null)
        {
            // The statement is recorded and the values are not: the statement is what explains a
            // failure later, while the values are row data that has no business in a log.
            _logger.LogInformation("Running read-only statement: {Statement}", statement);
        }

        try
        {
            // The connection is opened inside the guard of the failure handling, because a
            // database that cannot be reached is a business failure like any other: reporting it as
            // a result is what keeps it from escaping as an exception the SDK would flatten
            // (ADR 0010).
            await using var connection = await _provider.CreateReadOnlyConnectionAsync(
                _connectionString, cancellationToken);

            var outcome = await operation(connection, cancellationToken);

            return outcome.IsFailure
                ? Failed(toolName, outcome.FailureMessage!)
                : ToolResults.Success(outcome.Payload);
        }
        catch (QueryTimedOutException timedOut)
        {
            return Failed(toolName, QueryErrors.TimedOut(timedOut.Seconds));
        }
        catch (DbException databaseFailure)
        {
            return Failed(toolName, QueryErrors.DatabaseFailure(databaseFailure.Message));
        }
        catch (InvalidOperationException driverFailure) when (driverFailure is not ObjectDisposedException)
        {
            // Measured on Microsoft.Data.Sqlite 10.0.12: a statement whose placeholder has no
            // parameter is reported as an InvalidOperationException rather than as a DbException,
            // so catching only DbException would let the caller's own mistake — the likeliest one
            // there is — escape as the generic sentence the SDK substitutes for any exception
            // (ADR 0010).
            return Failed(toolName, QueryErrors.DatabaseFailure(driverFailure.Message));
        }
    }

    /// <summary>
    /// Reports a failure the client can read and records it as a warning.
    /// </summary>
    /// <param name="toolName">The client-facing name of the Tool that failed.</param>
    /// <param name="message">What went wrong, in words meant for the caller.</param>
    /// <returns>The failed result.</returns>
    private CallToolResult Failed(string toolName, string message)
    {
        _logger.LogWarning("{Tool} failed: {Reason}", toolName, message);

        return ToolResults.Failure(message);
    }
}
