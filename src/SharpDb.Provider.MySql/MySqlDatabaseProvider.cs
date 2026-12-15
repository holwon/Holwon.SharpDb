using System.Data.Common;
using MySqlConnector;
using SharpDb.Abstractions;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Connections;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.MySql;

/// <summary>
/// Serves MySQL databases, reaching them exclusively through the Driver this project owns.
/// </summary>
public sealed class MySqlDatabaseProvider : IDatabaseProvider
{
    /// <summary>
    /// Puts the session in read-only mode; every write it would carry is refused by the server.
    /// </summary>
    private const string EnterReadOnlySession = "SET SESSION TRANSACTION READ ONLY";

    /// <summary>
    /// The shared introspection module configured with MySQL's SQL and engine facts.
    /// </summary>
    private static readonly SchemaIntrospection<string> Introspection =
        new(MySqlIntrospection.Facts);

    /// <inheritdoc/>
    public string Type => "mysql";

    /// <inheritdoc/>
    /// <remarks>
    /// The generic dialect, deliberately: measured, the PostgreSQL dialect does not accept
    /// back-quoted identifiers, which MySQL SQL is written with. The denied functions are the four
    /// that were refused before a policy existed, so declaring them changes nothing.
    /// </remarks>
    public ReadOnlyPolicy Policy => SharedReadOnlyPolicy.Generic;

    /// <inheritdoc/>
    /// <remarks>
    /// Read-only cannot ride along in the connection string here, so the session is switched to
    /// read-only immediately after connecting and before the connection is handed out — the mode
    /// is in force before a single statement runs (ADR 0002, layer 2).
    /// </remarks>
    public async Task<DbConnection> CreateReadOnlyConnectionAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var builder = new MySqlConnectionStringBuilder(connectionString);

        return await ConnectionOpening.OpenAsync(
            () => new MySqlConnection(builder.ConnectionString),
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
