using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SharpDb.Abstractions;
using SharpDb.Core.Configuration;
using SharpDb.Core.Execution;
using SharpDb.Core.Guard;

namespace SharpDb.Core.Mcp;

/// <summary>
/// The Tool that runs a caller's read-only statement against the connected database.
/// </summary>
/// <remarks>
/// This is the only Tool whose SQL comes from the client, and therefore the only one that consults
/// the Guard. The refusal happens before a connection is opened, so a statement the server will not
/// run never reaches the database at all (ADR 0002).
/// <para>
/// Every call opens its own connection and closes it, so calls neither share state nor depend on
/// one another (ADR 0003).
/// </para>
/// </remarks>
/// <param name="provider">The Provider serving the database this process is bound to.</param>
/// <param name="options">The configuration read at startup, which carries the limits and the timeout.</param>
/// <param name="guard">The read-only Guard, built from the selected Provider's policy.</param>
/// <param name="logger">Where the statement and any failure are recorded.</param>
/// <exception cref="InvalidOperationException">
/// The configuration carries no connection string, which means the Tools were wired ahead of the
/// startup check that guarantees one (ADR 0007).
/// </exception>
public sealed class QueryTools(
    IDatabaseProvider provider,
    SharpDbOptions options,
    ReadOnlyGuard guard,
    ILogger<QueryTools> logger)
{
    /// <summary>
    /// The shared execution path every call runs through: connection lifecycle, failure
    /// translation, logging and result wrapping.
    /// </summary>
    private readonly ToolExecution _execution = new(provider, options, logger);

    /// <summary>
    /// Runs one read-only statement and returns its result set.
    /// </summary>
    /// <param name="sql">The statement to run, exactly as the caller wrote it.</param>
    /// <param name="parameters">The values for its placeholders, which may be absent.</param>
    /// <param name="maxRows">The greatest number of rows to return, which may be absent.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The result set, or a failure the client can read.</returns>
    /// <remarks>
    /// A statement that is not read-only, a statement the database refuses, and a statement that
    /// outlives its timeout are all reported as failed results rather than as exceptions, because
    /// the SDK would replace any exception's message with a generic sentence and the caller would
    /// never learn what to change (ADR 0010).
    /// </remarks>
    [McpServerTool(ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Run one read-only SQL statement and return its result set. "
        + "Only SELECT, EXPLAIN, SHOW, DESCRIBE/DESC and VALUES statements are run; anything else is refused before it reaches the database. "
        + "The database must support the statement's syntax. "
        + "The reply has a columns array and a rows array of arrays, so each column is named once. "
        + "A truncated marker is present only when the row limit cut the answer short.")]
    public async Task<CallToolResult> ExecuteQueryAsync(
        [Description("The single read-only statement to run, with @name placeholders for any values.")] string sql,
        [Description("Values for the statement's @name placeholders, keyed by the name without its @ prefix.")]
        Dictionary<string, JsonElement>? parameters = null,
        [Description("The greatest number of rows to return. Cut down to the server's maximum when larger; "
            + "the configured default when absent.")]
        int? maxRows = null,
        CancellationToken cancellationToken = default)
    {
        var decision = guard.Inspect(sql);
        if (!decision.IsAllowed)
        {
            return _execution.Reject("execute_query", decision.Reason!);
        }

        // A placeholder the caller gave no value for is refused here rather than left to the
        // Driver. Measured, the engines disagree about one: SQLite and MySQL
        // refuse the statement, while PostgreSQL parses the leftover @ as its absolute-value
        // operator and answers with rows the caller never asked for. A wrong answer that looks
        // like a right one is the one outcome this server must never produce (ADR 0010).
        var bindings = QueryParameters.From(parameters);
        if (ParameterPlaceholders.FindUnbound(sql, bindings) is { } unbound)
        {
            return _execution.Reject(
                "execute_query",
                $"No value was supplied for the placeholder @{unbound}. "
                + "Add it to the parameters object under its name without the @ prefix.");
        }

        var rowLimit = RowLimitFor(maxRows);

        // The statement is rewritten for the engine that spells a placeholder differently, and only
        // that: Oracle wants `:name` where every other engine in use wants `@name`. Both checks
        // above read the statement as the caller wrote it — the Guard classifies it and the
        // placeholder scan names a missing value — so only what is handed to the Driver changes.
        var statement = PlaceholderTranslation.ForDialect(sql, provider.Policy.Dialect);

        return await _execution.RunAsync(
            "execute_query",
            async (connection, token) =>
            {
                var result = await QueryExecutor.ExecuteAsync(
                    connection,
                    statement,
                    bindings,
                    rowLimit,
                    options.TimeoutSeconds,
                    token);

                // The result set is written in the same shape the schema Tools build: the columns
                // are named once, each row is a list of values in that order, and the truncation
                // marker is present only when the answer was actually cut short.
                return ToolOutcome.Success(new
                {
                    result.Columns,
                    result.Rows,
                    Truncated = result.Truncated ? (bool?)true : null,
                });
            },
            cancellationToken,
            statement: sql);
    }

    /// <summary>
    /// Reads the row limit a call runs with.
    /// </summary>
    /// <param name="requested">The limit the caller asked for, which may be absent.</param>
    /// <returns>The limit to apply, which is at least one and never above the server's maximum.</returns>
    /// <remarks>
    /// Asking for more rows than the server allows is not an error, and neither is asking for a
    /// nonsensical number: the request is cut to the range the server supports and the call goes
    /// ahead. The lower bound exists because a limit of zero would return nothing while still
    /// claiming to answer.
    /// </remarks>
    private int RowLimitFor(int? requested)
    {
        var maximum = Math.Max(options.MaxRows, 1);
        var limit = requested ?? options.DefaultMaxRows;

        return Math.Clamp(limit, 1, maximum);
    }
}
