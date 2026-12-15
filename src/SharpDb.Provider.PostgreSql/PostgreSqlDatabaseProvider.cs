using System.Data.Common;
using Npgsql;
using SharpDb.Abstractions;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Connections;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.PostgreSql;

/// <summary>
/// Serves PostgreSQL databases, reaching them exclusively through the Driver this project owns.
/// </summary>
public sealed class PostgreSqlDatabaseProvider : IDatabaseProvider
{
    /// <summary>
    /// Puts the session's transactions in read-only mode; every write is refused by the server.
    /// </summary>
    /// <remarks>
    /// This is the spelling that works, and the one that looks right but does not is worth naming:
    /// <c>SET SESSION TRANSACTION READ ONLY</c> — which is what MySQL's Provider sends — is
    /// accepted by PostgreSQL and applies <em>only to the current transaction</em>. Under the
    /// Driver's own autocommit that transaction has already ended, so the statement is granted,
    /// the next <c>INSERT</c> succeeds, and a Provider that had sent it would look read-only while
    /// being nothing of the kind. Measured on PostgreSQL 16.15.
    /// <para>
    /// <c>CHARACTERISTICS</c> is what makes the setting a property of the session, so it outlives
    /// the transaction that set it.
    /// </para>
    /// </remarks>
    private const string EnterReadOnlySession = "SET SESSION CHARACTERISTICS AS TRANSACTION READ ONLY";

    /// <summary>
    /// The shared introspection module configured with PostgreSQL's SQL and engine facts.
    /// </summary>
    private static readonly SchemaIntrospection<uint> Introspection =
        new(PostgreSqlIntrospection.Facts);

    /// <inheritdoc/>
    public string Type => "postgresql";

    /// <inheritdoc/>
    /// <remarks>
    /// PostgreSQL's own dialect, which is what the Guard needs in order to read the engine's
    /// ordinary SQL: measured, the generic dialect cannot parse <c>FILTER (WHERE …)</c>, a
    /// collective form that appears in perfectly read-only aggregates. The denied functions are
    /// the ones that read the server's own files — and they matter more here than anywhere else,
    /// because measured on 16.15 those functions still work inside a read-only session.
    /// </remarks>
    public ReadOnlyPolicy Policy => PostgreSqlReadOnlyPolicy.Definition;

    /// <inheritdoc/>
    /// <remarks>
    /// Read-only is switched on immediately after connecting and before the connection is handed
    /// out, so the mode is in force before a single statement runs (ADR 0002, layer 2).
    /// </remarks>
    public async Task<DbConnection> CreateReadOnlyConnectionAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        return await ConnectionOpening.OpenAsync(
            () => new NpgsqlConnection(connectionString),
            static async (connection, token) =>
            {
                await using var command = connection.CreateCommand();
                command.CommandText = EnterReadOnlySession;
                await command.ExecuteNonQueryAsync(token);
            },
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<TableInfo>> ListTablesAsync(
        DbConnection connection,
        CancellationToken cancellationToken) =>
        Introspection.ListTablesAsync(connection, cancellationToken);

    /// <inheritdoc/>
    public Task<TableSchema?> DescribeTableAsync(
        DbConnection connection,
        string tableName,
        CancellationToken cancellationToken) =>
        Introspection.DescribeTableAsync(connection, tableName, cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> ListDatabasesAsync(
        DbConnection connection,
        CancellationToken cancellationToken) =>
        Introspection.ListDatabasesAsync(connection, cancellationToken);
}
