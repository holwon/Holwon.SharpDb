using System.Data.Common;
using MySqlConnector;
using SharpDb.Abstractions;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Connections;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.MariaDb;

/// <summary>
/// Serves MariaDB databases, reaching them through the Driver this project shares with the MySQL
/// Provider — <c>MySqlConnector</c> speaks both protocols.
/// </summary>
public sealed class MariaDbDatabaseProvider : IDatabaseProvider
{
    /// <summary>
    /// Puts the session in read-only mode; every write it would carry is refused by the server.
    /// </summary>
    /// <remarks>
    /// The session-scoped form, and deliberately not the shorter <c>SET TRANSACTION READ ONLY</c>.
    /// Measured on MariaDB 11.4, the two are not equivalent: the shorter form refuses an INSERT
    /// but lets <c>CREATE TABLE</c> through — its one-shot flag guards the current transaction
    /// only, and DDL implicitly commits it and then runs outside it, which is the same hole ADR
    /// 0014 records for Oracle. The <c>SESSION</c> form holds for every transaction in the
    /// session, so it refuses DML and DDL alike. It is also the statement the MySQL Provider
    /// issues, so the two engines share it rather than differ over it.
    /// </remarks>
    private const string EnterReadOnlySession = "SET SESSION TRANSACTION READ ONLY";

    /// <summary>
    /// The shared introspection module configured with MariaDB's SQL and engine facts.
    /// </summary>
    private static readonly SchemaIntrospection<string> Introspection =
        new(MariaDbIntrospection.Facts);

    /// <inheritdoc/>
    public string Type => "mariadb";

    /// <inheritdoc/>
    /// <remarks>
    /// The generic dialect, deliberately: MariaDB's SQL is written with back-quoted identifiers and
    /// the same function names as MySQL, which the PostgreSQL dialect would not accept. The denied
    /// functions are the four that were refused before a policy existed, so declaring them changes
    /// nothing.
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
