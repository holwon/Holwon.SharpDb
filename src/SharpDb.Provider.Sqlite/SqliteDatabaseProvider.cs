using System.Data.Common;
using Microsoft.Data.Sqlite;
using SharpDb.Abstractions;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Connections;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.Sqlite;

/// <summary>
/// Serves SQLite databases, reaching one exclusively through the SQLite Driver this project owns.
/// </summary>
public sealed class SqliteDatabaseProvider : IDatabaseProvider
{
    /// <summary>
    /// The shared introspection module configured with SQLite's SQL and engine facts.
    /// </summary>
    private static readonly SchemaIntrospection<string> Introspection =
        new(SqliteIntrospection.Facts);

    /// <inheritdoc/>
    public string Type => "sqlite";

    /// <inheritdoc/>
    /// <remarks>
    /// The generic dialect, which is what this engine's SQL has always been read with: it accepts
    /// double-quoted identifiers, and it refuses SQLite's <c>[bracketed]</c> form, an accepted gap
    /// (ADR 0005).
    /// </remarks>
    public ReadOnlyPolicy Policy => SharedReadOnlyPolicy.Generic;

    /// <inheritdoc/>
    /// <remarks>
    /// Read-only is expressed in the connection string itself, so the engine opens the file
    /// read-only and the mode is in force before a single statement runs (ADR 0002, layer 2).
    /// </remarks>
    public async Task<DbConnection> CreateReadOnlyConnectionAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString)
        {
            Mode = SqliteOpenMode.ReadOnly,
        };

        return await ConnectionOpening.OpenAsync(
            () => new SqliteConnection(builder.ConnectionString),
            configureReadOnly: null,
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
