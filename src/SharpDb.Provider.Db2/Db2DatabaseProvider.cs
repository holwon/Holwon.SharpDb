using System.Data.Common;
using IBM.Data.Db2;
using SharpDb.Abstractions;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Connections;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.Db2;

/// <summary>
/// Serves IBM Db2 LUW databases, reaching them exclusively through the Driver this project owns.
/// </summary>
/// <remarks>
/// This engine's properties shape the whole Provider, and each was measured rather than assumed.
/// <para>
/// The first is that Db2 LUW has no engine-level read-only mode at all: <c>SET TRANSACTION READ
/// ONLY</c> is a syntax error, <c>SET SESSION TRANSACTION READ ONLY</c> likewise, and the
/// connection string carries no read-only intent keyword. <c>FOR READ ONLY</c> is a cursor hint
/// that does not prevent DML. The Provider therefore opens the connection as-is, with no read-only
/// modifier: the three-layer model degrades to two layers on this engine (Guard + account
/// privileges), and that is the engine's fact rather than anything SharpDb imposes (ADR 0019).
/// </para>
/// <para>
/// The second is identifier case. Db2 folds an unquoted identifier to upper case, so an object
/// created as <c>readings</c> is stored as <c>READINGS</c> and is reached by a caller writing
/// <c>readings</c>. A name the catalogue holds in all upper case is therefore reported here in
/// lower case — which is how a caller writes it, and how every other engine in this project spells
/// it — while a name that is not all upper case came from a quoted identifier and is reported
/// exactly as the catalogue holds it.
/// </para>
/// <para>
/// The third is that introspection reads the <c>SYSCAT.*</c> catalogue views rather than
/// <c>information_schema</c>, so an account needs no privilege beyond the <c>SELECT</c> it already
/// has. The connection's own schema (<c>CURRENT SCHEMA</c>) is the scope.
/// </para>
/// </remarks>
public sealed class Db2DatabaseProvider : IDatabaseProvider
{
    /// <summary>
    /// The shared introspection module configured with Db2's SQL and engine facts.
    /// </summary>
    private static readonly SchemaIntrospection<string> Introspection =
        new(Db2Introspection.Facts);

    /// <inheritdoc/>
    public string Type => "db2";

    /// <inheritdoc/>
    /// <remarks>
    /// Db2's own dialect, and no denied function names. The dialect value is what makes Core
    /// replace every <c>@name</c> placeholder with <c>?</c>, because this Driver binds by position.
    /// </remarks>
    public ReadOnlyPolicy Policy => Db2ReadOnlyPolicy.Definition;

    /// <inheritdoc/>
    /// <remarks>
    /// Db2 LUW has no engine-level read-only mode: <c>SET TRANSACTION READ ONLY</c> is a syntax
    /// error, <c>SET SESSION TRANSACTION READ ONLY</c> likewise, and the connection string has no
    /// read-only intent keyword. The connection is opened as-is, with no read-only modifier. The
    /// only boundary between the caller and a write is the account's privileges (ADR 0019).
    /// </remarks>
    public async Task<DbConnection> CreateReadOnlyConnectionAsync(
        string connectionString,
        CancellationToken cancellationToken) =>
        await ConnectionOpening.OpenAsync(
            () => new DB2Connection(connectionString),
            configureReadOnly: null,
            cancellationToken);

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