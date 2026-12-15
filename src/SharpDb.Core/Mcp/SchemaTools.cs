using System.ComponentModel;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SharpDb.Abstractions;
using SharpDb.Abstractions.Schema;
using SharpDb.Core.Configuration;

namespace SharpDb.Core.Mcp;

/// <summary>
/// The Tools that report what the connected database holds: its tables and views, the structure of
/// one of them, and the databases the connection can see.
/// </summary>
/// <remarks>
/// No Tool consults the Guard. The Guard polices SQL that arrives from the client; what these
/// Tools run is introspection SQL the Provider wrote, which has no injection surface, and the
/// connection it runs on is already read-only at the engine (ADR 0002).
/// <para>
/// Each call opens its own connection and closes it, so calls neither share state nor depend on
/// one another (ADR 0003).
/// </para>
/// </remarks>
/// <param name="provider">The Provider serving the database this process is bound to.</param>
/// <param name="options">The configuration read at startup, which carries the connection string.</param>
/// <param name="logger">Where any failure is recorded.</param>
/// <exception cref="InvalidOperationException">
/// The configuration carries no connection string, which means the Tools were wired ahead of the
/// startup check that guarantees one (ADR 0007).
/// </exception>
public sealed class SchemaTools(IDatabaseProvider provider, SharpDbOptions options, ILogger<SchemaTools> logger)
{
    /// <summary>
    /// The shared execution path every call runs through: connection lifecycle, failure
    /// translation, logging and result wrapping.
    /// </summary>
    private readonly ToolExecution _execution = new(provider, options, logger);

    /// <summary>
    /// Lists every table and view in the connected database.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The listing, or a failure the client can read.</returns>
    [McpServerTool(ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List the tables and views in the connected database. "
        + "Each entry has a name, a type (\"table\" or \"view\") and a comment when the database provides one. "
        + "Ordered by name.")]
    public async Task<CallToolResult> ListTablesAsync(CancellationToken cancellationToken) =>
        await _execution.RunAsync(
            "list_tables",
            async (connection, token) =>
            {
                var tables = await provider.ListTablesAsync(connection, token);

                return ToolOutcome.Success(tables.Select(table => new
                {
                    table.Name,
                    Type = table.Type == TableType.View ? "view" : "table",
                    table.Comment,
                }));
            },
            cancellationToken);

    /// <summary>
    /// Describes one table or view: its columns, primary key, foreign keys and indexes.
    /// </summary>
    /// <param name="table">The name of the table or view to describe.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The description, or a failure the client can read.</returns>
    /// <remarks>
    /// A name that matches nothing is a business failure rather than an empty answer, because the
    /// caller asked about one specific table and learning it does not exist is worth more than a
    /// blank structure it might read as "a table with no columns".
    /// </remarks>
    [McpServerTool(ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Describe one table or view: its columns (name, position, declared type, nullable, "
        + "default, auto-increment, comment), its primary key, its foreign keys and its indexes. "
        + "The primary key is a list of column names, and it is not repeated among the indexes. "
        + "Fields with no value are left out.")]
    public async Task<CallToolResult> DescribeTableAsync(
        [Description("The name of the table or view to describe.")] string table,
        CancellationToken cancellationToken) =>
        await _execution.RunAsync(
            "describe_table",
            async (connection, token) =>
            {
                var schema = await provider.DescribeTableAsync(connection, table, token);

                return schema is null
                    ? ToolOutcome.Failure($"Table '{table}' does not exist.")
                    : ToolOutcome.Success(new
                    {
                        schema.Name,
                        Type = schema.Type == TableType.View ? "view" : "table",
                        schema.Comment,
                        schema.Columns,
                        schema.PrimaryKey,
                        schema.ForeignKeys,
                        schema.Indexes,
                    });
            },
            cancellationToken);

    /// <summary>
    /// Lists the databases the connection can see.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The listing, or a failure the client can read.</returns>
    [McpServerTool(ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List the databases visible to this connection. "
        + "This is informational only: the server is bound to one database, and every other tool operates on it. "
        + "The other databases cannot be queried.")]
    public async Task<CallToolResult> ListDatabasesAsync(CancellationToken cancellationToken) =>
        await _execution.RunAsync(
            "list_databases",
            async (connection, token) =>
            {
                var databases = await provider.ListDatabasesAsync(connection, token);

                return ToolOutcome.Success(databases);
            },
            cancellationToken);
}
