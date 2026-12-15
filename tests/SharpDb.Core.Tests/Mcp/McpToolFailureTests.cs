using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SharpDb.Core.Configuration;
using SharpDb.Core.Execution;

namespace SharpDb.Core.Tests.Mcp;

/// <summary>
/// The failure surface of the four Tools as a client sees it: a database or Driver failure comes
/// back as a readable error result, paths are hidden, and a failure this server caused is not
/// disguised as an answer about the database.
/// </summary>
/// <remarks>
/// Every test calls a real in-process <see cref="McpClient"/> against the real server, so the
/// assertion target is the <see cref="CallToolResult"/> an AI client receives rather than an
/// internal method call. The Provider is the double, configured to fail at the point under test.
/// </remarks>
public class McpToolFailureTests
{
    /// <summary>
    /// A database failure from any Tool is reported as a failed result with the database's own
    /// message behind the agreed prefix.
    /// </summary>
    /// <param name="toolName">The Tool whose call fails.</param>
    [Theory]
    [InlineData("list_tables")]
    [InlineData("describe_table")]
    [InlineData("list_databases")]
    [InlineData("execute_query")]
    public async Task Each_tool_reports_a_DbException_as_a_database_error(string toolName)
    {
        var provider = FailingAt(toolName, () => new StubDbException("database refused the call"));
        await using var session = await McpSession.StartAsync(provider);

        var result = await CallAsync(session.Client, toolName);

        Assert.True(result.IsError);
        Assert.Equal("Database error: database refused the call", ErrorOf(result));
    }

    /// <summary>
    /// A Driver that reports a failure as <see cref="InvalidOperationException"/> is treated like
    /// a database failure by every Tool, because that is how a Driver reports a statement problem.
    /// </summary>
    /// <param name="toolName">The Tool whose call fails.</param>
    [Theory]
    [InlineData("list_tables")]
    [InlineData("describe_table")]
    [InlineData("list_databases")]
    [InlineData("execute_query")]
    public async Task Each_tool_reports_a_driver_InvalidOperationException_as_a_database_error(string toolName)
    {
        var provider = FailingAt(toolName, () => new InvalidOperationException("no parameter supplied"));
        await using var session = await McpSession.StartAsync(provider);

        var result = await CallAsync(session.Client, toolName);

        Assert.True(result.IsError);
        Assert.Equal("Database error: no parameter supplied", ErrorOf(result));
    }

    /// <summary>
    /// A file path inside a database's message is replaced by a placeholder before the message
    /// reaches the client, whichever Tool reported it.
    /// </summary>
    /// <param name="toolName">The Tool whose call fails.</param>
    [Theory]
    [InlineData("list_tables")]
    [InlineData("describe_table")]
    [InlineData("list_databases")]
    [InlineData("execute_query")]
    public async Task Each_tool_hides_a_file_path_in_a_database_error(string toolName)
    {
        var provider = FailingAt(
            toolName,
            () => new StubDbException(@"SQLite Error 14: 'unable to open database file: C:\data\sharpdb.sqlite'."));
        await using var session = await McpSession.StartAsync(provider);

        var result = await CallAsync(session.Client, toolName);

        Assert.True(result.IsError);
        var error = ErrorOf(result);
        Assert.Equal(
            "Database error: SQLite Error 14: 'unable to open database file: <path>'.",
            error);
        Assert.DoesNotContain("sharpdb.sqlite", error);
    }

    /// <summary>
    /// A query that outlives its timeout reports the timeout and what to do about it, and the
    /// connection it ran on is disposed.
    /// </summary>
    [Fact]
    public async Task A_query_that_outlives_the_timeout_reports_the_timeout_message()
    {
        var disposed = false;
        var provider = new StubDatabaseProvider(
            openConnection: _ => Task.FromResult<DbConnection>(new HangingDbConnection(() =>
            {
                disposed = true;
            })));
        var options = new SharpDbOptions
        {
            Type = "stub",
            ConnectionString = "stub",
            TimeoutSeconds = 1,
        };
        var logs = new LogCapture();
        await using var session = await McpSession.StartAsync(provider, options, logs);

        var result = await CallAsync(session.Client, "execute_query");

        Assert.True(result.IsError);
        Assert.Equal(QueryErrors.TimedOut(1), ErrorOf(result));
        Assert.True(disposed);
        Assert.Contains(
            logs.Warnings(),
            warning => warning.Contains("execute_query failed:", StringComparison.Ordinal));
    }

    /// <summary>
    /// An <see cref="ObjectDisposedException"/> means this server disposed something too early,
    /// so it is not translated into a database error and reaches the SDK's own catch instead.
    /// </summary>
    /// <param name="toolName">The Tool whose call fails.</param>
    [Theory]
    [InlineData("list_tables")]
    [InlineData("describe_table")]
    [InlineData("list_databases")]
    [InlineData("execute_query")]
    public async Task An_object_disposed_exception_is_not_translated_to_a_database_error(string toolName)
    {
        var provider = FailingAt(
            toolName,
            () => new ObjectDisposedException("connection", "The connection was disposed."));
        await using var session = await McpSession.StartAsync(provider);

        var result = await CallAsync(session.Client, toolName);

        Assert.True(result.IsError);
        var text = TextOf(result);
        Assert.DoesNotContain("Database error:", text);
        Assert.Contains($"An error occurred invoking '{toolName}'", text);
    }

    /// <summary>
    /// A table that does not exist keeps its dedicated message rather than becoming a database
    /// failure, and the shared failure path still records a warning.
    /// </summary>
    [Fact]
    public async Task Describe_table_keeps_its_dedicated_missing_table_message_and_logs_a_warning()
    {
        var logs = new LogCapture();
        await using var session = await McpSession.StartAsync(loggerProvider: logs);

        var result = await session.Client.CallToolAsync(
            "describe_table",
            new Dictionary<string, object?> { ["table"] = "no_such_table" });

        Assert.True(result.IsError);
        Assert.Equal("Table 'no_such_table' does not exist.", ErrorOf(result));
        Assert.Contains(
            logs.Warnings(),
            warning => warning.Contains(
                "describe_table failed: Table 'no_such_table' does not exist.",
                StringComparison.Ordinal));
    }

    /// <summary>
    /// Every Tool logs its failures as warnings under the shared failure path.
    /// </summary>
    /// <param name="toolName">The Tool whose call fails.</param>
    [Theory]
    [InlineData("list_tables")]
    [InlineData("describe_table")]
    [InlineData("list_databases")]
    [InlineData("execute_query")]
    public async Task Each_tool_logs_its_failure_as_a_warning(string toolName)
    {
        var provider = FailingAt(toolName, () => new StubDbException("catalog query denied"));
        var logs = new LogCapture();
        await using var session = await McpSession.StartAsync(provider, loggerProvider: logs);

        var result = await CallAsync(session.Client, toolName);

        Assert.True(result.IsError);
        Assert.Contains(
            logs.Warnings(),
            warning => warning.Contains(
                $"{toolName} failed: Database error: catalog query denied",
                StringComparison.Ordinal));
    }

    /// <summary>
    /// A statement the Guard refuses is answered before any connection is opened, and the refusal
    /// is recorded through the shared failure path.
    /// </summary>
    [Fact]
    public async Task A_guard_rejection_never_opens_a_connection_and_is_logged()
    {
        var provider = new StubDatabaseProvider();
        var logs = new LogCapture();
        await using var session = await McpSession.StartAsync(provider, loggerProvider: logs);

        var result = await session.Client.CallToolAsync(
            "execute_query",
            new Dictionary<string, object?> { ["sql"] = "DELETE FROM users" });

        Assert.True(result.IsError);
        var error = ErrorOf(result);
        Assert.Contains("Statement rejected", error);
        Assert.Equal(0, provider.OpenAttempts);
        Assert.Contains(
            logs.Warnings(),
            warning => warning.Contains("execute_query failed: " + error, StringComparison.Ordinal));
    }

    /// <summary>
    /// A missing placeholder value is refused by name before any connection is opened, and the
    /// refusal is recorded through the shared failure path.
    /// </summary>
    [Fact]
    public async Task An_unbound_placeholder_never_opens_a_connection_and_is_logged()
    {
        var provider = new StubDatabaseProvider();
        var logs = new LogCapture();
        await using var session = await McpSession.StartAsync(provider, loggerProvider: logs);

        var result = await session.Client.CallToolAsync(
            "execute_query",
            new Dictionary<string, object?> { ["sql"] = "SELECT * FROM users WHERE id = @id" });

        Assert.True(result.IsError);
        var error = ErrorOf(result);
        Assert.Contains("@id", error);
        Assert.Equal(0, provider.OpenAttempts);
        Assert.Contains(
            logs.Warnings(),
            warning => warning.Contains("execute_query failed: " + error, StringComparison.Ordinal));
    }

    /// <summary>
    /// The shared execution path disposes the connection even when the Provider fails partway
    /// through the call.
    /// </summary>
    [Fact]
    public async Task A_schema_tool_disposes_its_connection_when_the_provider_fails()
    {
        var provider = FailingAt("list_tables", () => new StubDbException("catalog query denied"));
        await using var session = await McpSession.StartAsync(provider);

        var result = await CallAsync(session.Client, "list_tables");

        Assert.True(result.IsError);
        Assert.Equal(1, provider.DisposedConnections);
    }

    /// <summary>
    /// Builds a Provider whose one operation named by the Tool throws the injected exception.
    /// </summary>
    /// <param name="toolName">The Tool whose Provider entry point fails.</param>
    /// <param name="failure">Creates the exception to throw.</param>
    /// <returns>The configured Provider.</returns>
    /// <remarks>
    /// The query Tool reaches the database through connection creation first, so its failure is
    /// injected there; the schema Tools reach it through their own catalog method, so each of
    /// those fails inside the operation the Tool hands to the shared execution path.
    /// </remarks>
    private static StubDatabaseProvider FailingAt(string toolName, Func<Exception> failure) => toolName switch
    {
        "list_tables" => new StubDatabaseProvider(listTables: (_, _) => throw failure()),
        "describe_table" => new StubDatabaseProvider(describeTable: (_, _, _) => throw failure()),
        "list_databases" => new StubDatabaseProvider(listDatabases: (_, _) => throw failure()),
        "execute_query" => new StubDatabaseProvider(openConnection: _ => throw failure()),
        _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Unknown Tool."),
    };

    /// <summary>
    /// Calls one of the four Tools with arguments that would otherwise succeed.
    /// </summary>
    /// <param name="client">The connected client.</param>
    /// <param name="toolName">The Tool to call.</param>
    /// <returns>The call's result.</returns>
    private static async Task<CallToolResult> CallAsync(McpClient client, string toolName)
    {
        var arguments = toolName switch
        {
            "execute_query" => new Dictionary<string, object?> { ["sql"] = "SELECT 1" },
            "describe_table" => new Dictionary<string, object?> { ["table"] = "users" },
            _ => new Dictionary<string, object?>(),
        };

        return await client.CallToolAsync(toolName, arguments);
    }

    /// <summary>
    /// The text a call answered with, taken from its first text block.
    /// </summary>
    /// <param name="result">The call's result.</param>
    /// <returns>The payload text.</returns>
    private static string TextOf(CallToolResult result) =>
        Assert.Single(result.Content.OfType<TextContentBlock>()).Text;

    /// <summary>
    /// The error message inside a failed result our Tools crafted.
    /// </summary>
    /// <param name="result">The failed result.</param>
    /// <returns>The message the client reads.</returns>
    private static string ErrorOf(CallToolResult result)
    {
        using var payload = JsonDocument.Parse(TextOf(result));

        return payload.RootElement.GetProperty("error").GetString()!;
    }

    /// <summary>
    /// A database exception carrying a chosen message, so a test can present the wording a Driver
    /// would report.
    /// </summary>
    /// <param name="message">The message the Driver would have reported.</param>
    private sealed class StubDbException(string message) : DbException(message);

    /// <summary>
    /// A connection whose command never finishes until the timeout cancels it.
    /// </summary>
    /// <param name="onDispose">Records that the connection was disposed.</param>
    private sealed class HangingDbConnection(Action onDispose) : DbConnection
    {
        /// <summary>
        /// Whether the disposal callback has already run.
        /// </summary>
        private int _disposed;

        /// <inheritdoc/>
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;

        /// <inheritdoc/>
        public override string Database => string.Empty;

        /// <inheritdoc/>
        public override string DataSource => string.Empty;

        /// <inheritdoc/>
        public override string ServerVersion => string.Empty;

        /// <inheritdoc/>
        public override ConnectionState State => ConnectionState.Open;

        /// <inheritdoc/>
        public override void ChangeDatabase(string databaseName) { }

        /// <inheritdoc/>
        public override void Close() { }

        /// <inheritdoc/>
        public override void Open() { }

        /// <inheritdoc/>
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
            throw new NotSupportedException("The timing double runs no transactions.");

        /// <inheritdoc/>
        protected override DbCommand CreateDbCommand() => new HangingDbCommand(this);

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                onDispose();
            }

            base.Dispose(disposing);
        }

        /// <inheritdoc/>
        public override ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// A command whose execution waits until its cancellation token is cancelled.
    /// </summary>
    /// <param name="connection">The connection the command belongs to.</param>
    private sealed class HangingDbCommand(DbConnection connection) : DbCommand
    {
        /// <inheritdoc/>
        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;

        /// <inheritdoc/>
        public override int CommandTimeout { get; set; }

        /// <inheritdoc/>
        public override CommandType CommandType { get; set; }

        /// <inheritdoc/>
        public override bool DesignTimeVisible { get; set; }

        /// <inheritdoc/>
        public override UpdateRowSource UpdatedRowSource { get; set; }

        /// <inheritdoc/>
        protected override DbConnection? DbConnection
        {
            get => connection;
            set { }
        }

        /// <inheritdoc/>
        protected override DbParameterCollection DbParameterCollection =>
            throw new NotSupportedException("The timing double takes no parameters.");

        /// <inheritdoc/>
        protected override DbTransaction? DbTransaction { get; set; }

        /// <inheritdoc/>
        public override void Cancel() { }

        /// <inheritdoc/>
        public override int ExecuteNonQuery() => throw new NotSupportedException("The timing double reads nothing.");

        /// <inheritdoc/>
        public override object? ExecuteScalar() => throw new NotSupportedException("The timing double reads nothing.");

        /// <inheritdoc/>
        public override void Prepare() { }

        /// <inheritdoc/>
        protected override DbParameter CreateDbParameter() =>
            throw new NotSupportedException("The timing double takes no parameters.");

        /// <inheritdoc/>
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
            throw new NotSupportedException("The timing double reads nothing.");

        /// <inheritdoc/>
        protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(
            CommandBehavior behavior,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);

            throw new InvalidOperationException("The delay cannot complete without cancellation.");
        }
    }

    /// <summary>
    /// Captures the logs a session emits so a test can assert the warning a failure recorded.
    /// </summary>
    private sealed class LogCapture : ILoggerProvider
    {
        /// <summary>
        /// Every log entry written while the provider was attached.
        /// </summary>
        private readonly ConcurrentQueue<LogEntry> _entries = new();

        /// <inheritdoc/>
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(this, categoryName);

        /// <inheritdoc/>
        public void Dispose() { }

        /// <summary>
        /// The rendered messages of every warning written.
        /// </summary>
        /// <returns>The warning messages, in the order they were written.</returns>
        internal IReadOnlyList<string> Warnings() => _entries
            .Where(entry => entry.Level == LogLevel.Warning)
            .Select(entry => entry.Message)
            .ToArray();

        /// <summary>
        /// Records one entry written by a logger.
        /// </summary>
        /// <param name="entry">The entry to record.</param>
        private void Add(LogEntry entry) => _entries.Enqueue(entry);

        /// <summary>
        /// One captured log entry.
        /// </summary>
        /// <param name="Category">The logger category.</param>
        /// <param name="Level">The entry's level.</param>
        /// <param name="Message">The rendered message.</param>
        private sealed record LogEntry(string Category, LogLevel Level, string Message);

        /// <summary>
        /// Writes every entry it receives to its owner.
        /// </summary>
        /// <param name="owner">The capture that holds the entries.</param>
        /// <param name="category">The logger category.</param>
        private sealed class CaptureLogger(LogCapture owner, string category) : ILogger
        {
            /// <inheritdoc/>
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            /// <inheritdoc/>
            public bool IsEnabled(LogLevel logLevel) => true;

            /// <inheritdoc/>
            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                owner.Add(new LogEntry(category, logLevel, formatter(state, exception)));
        }
    }
}
