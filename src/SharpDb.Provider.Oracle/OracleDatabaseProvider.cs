using System.Data.Common;
using Oracle.ManagedDataAccess.Client;
using SharpDb.Abstractions;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Connections;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.Oracle;

/// <summary>
/// Serves Oracle databases, reaching them exclusively through the Driver this project owns.
/// </summary>
/// <remarks>
/// The read-only guarantee has to be taken at <em>transaction</em> level. Oracle has no session-wide
/// read-only mode; what it has is <c>SET TRANSACTION READ ONLY</c>, which applies to the transaction
/// that runs it and to no other. Measured: sent on its own it enforces nothing — an <c>INSERT</c>,
/// an <c>UPDATE</c> and even a <c>CREATE TABLE</c> all succeed and commit — so the Provider begins
/// a transaction first and asks for the mode inside it. The transaction is never committed, so the
/// connection is handed out inside a read-only transaction that lasts exactly as long as the
/// connection does (ADR 0014).
/// <para>
/// Introspection reads the <c>ALL_*</c> dictionary views rather than the <c>DBA_*</c> ones, so an
/// account needs no privilege beyond the <c>SELECT</c> it already has (ADR 0014). The connection's
/// own schema is the scope, and <see cref="OracleIntrospection"/> carries the identifier-case
/// folding and the rest of the engine's facts.
/// </para>
/// </remarks>
public sealed class OracleDatabaseProvider : IDatabaseProvider
{
    /// <summary>
    /// Puts the current transaction in read-only mode.
    /// </summary>
    /// <remarks>
    /// The statement is worthless without a transaction to apply it to, which is why the Provider
    /// begins one first. Measured on Oracle XE 21.3: <c>SET TRANSACTION READ ONLY</c> executed on
    /// its own is granted, enforces nothing, and the write that follows it succeeds.
    /// </remarks>
    private const string EnterReadOnlyTransaction = "SET TRANSACTION READ ONLY";

    /// <summary>
    /// The shared introspection module configured with Oracle's SQL and engine facts.
    /// </summary>
    private static readonly SchemaIntrospection<string> Introspection =
        new(OracleIntrospection.Facts);

    /// <inheritdoc/>
    public string Type => "oracle";

    /// <inheritdoc/>
    /// <remarks>
    /// Oracle's own dialect, and no denied function names. The dialect value is what makes Core
    /// respell a placeholder <c>@name</c> as <c>:name</c>, which is the only spelling this Driver
    /// binds.
    /// </remarks>
    public ReadOnlyPolicy Policy => OracleReadOnlyPolicy.Definition;

    /// <inheritdoc/>
    /// <remarks>
    /// The order of the steps is the whole of it. The transaction is begun before the mode is asked
    /// for, because the mode applies to a transaction and to nothing else. <c>BindByName</c> is set
    /// before the connection is handed out, because this Driver binds by position by default and a
    /// positional binding of a named parameter is a wrong answer that looks like a right one.
    /// The transaction is deliberately never committed: it is what the read-only mode lives in, and
    /// disposing the connection rolls it back (ADR 0014).
    /// </remarks>
    public async Task<DbConnection> CreateReadOnlyConnectionAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        return await ConnectionOpening.OpenAsync(
            () => new OracleConnection(connectionString),
            static async (connection, token) =>
            {
                var oracleConnection = (OracleConnection)connection;

                // The handle is not kept: the connection owns the transaction, and letting it go
                // out of scope here is what leaves it open for the connection's whole life rather
                // than disposing it — which would end the read-only mode with it. The Driver's own
                // typed overload is used rather than the base one, because a command takes an
                // OracleTransaction and the base-typed one would not assign.
                var transaction = oracleConnection.BeginTransaction();

                await using (var command = oracleConnection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = EnterReadOnlyTransaction;
                    await command.ExecuteNonQueryAsync(token);
                }

                // Measured: this Driver binds by position unless told otherwise, and a positional
                // bind of a named placeholder silently fills the wrong column — or, when a
                // statement names a placeholder twice, raises rather than answering. Set on the
                // connection so that the statement the Tool runs — whose command Core builds —
                // binds by name too.
                oracleConnection.BindByName = true;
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