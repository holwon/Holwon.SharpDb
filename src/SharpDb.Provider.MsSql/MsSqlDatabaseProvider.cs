using System.Data.Common;
using Microsoft.Data.SqlClient;
using SharpDb.Abstractions;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Connections;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.MsSql;

/// <summary>
/// Serves SQL Server databases, reaching them exclusively through the Driver this project owns.
/// </summary>
/// <remarks>
/// Introspection reads the <c>sys</c> catalogue views rather than <c>information_schema</c>, for
/// the same reason the PostgreSQL Provider reads its catalogues: a column's declared type, an
/// <c>IDENTITY</c> flag, a comment, the order of a composite key's columns and the pairing of a
/// composite foreign key all survive only there. Measured, the standard views lose the pairing
/// outright and report a type without its length.
/// <para>
/// The names reported are the names this engine resolves, which is what makes them usable without
/// qualification: an object in the connection's default schema is reported bare, because
/// <c>FROM users</c> finds it, and an object anywhere else is reported schema-qualified, because
/// only <c>FROM reporting.totals</c> finds that. Measured, <c>OBJECT_ID('users')</c> resolves while
/// <c>OBJECT_ID('totals')</c> does not — which is the engine stating the rule this Provider
/// follows.
/// </para>
/// <para>
/// This Provider has no engine-level read-only mode to open, and says so rather than implying
/// otherwise: <see cref="CreateReadOnlyConnectionAsync"/> records the connection's read-only
/// <em>intent</em>, which is a real boundary only when the target is an Always On readable
/// secondary and is a no-op on a standalone instance (ADR 0016). What actually stands between a
/// bypassed Guard and a write on this engine is the privileges of the account in the connection
/// string, which the caller supplies and this Provider does not inspect.
/// </para>
/// </remarks>
public sealed class MsSqlDatabaseProvider : IDatabaseProvider
{
    /// <summary>
    /// The shared introspection module configured with SQL Server's SQL and engine facts.
    /// </summary>
    private static readonly SchemaIntrospection<int> Introspection =
        new(MsSqlIntrospection.Facts);

    /// <inheritdoc/>
    public string Type => "mssql";

    /// <inheritdoc/>
    /// <remarks>
    /// SQL Server's own dialect, which is what the Guard needs in order to read the engine's
    /// ordinary SQL: measured, the generic dialect refuses <c>[bracketed]</c> identifiers outright.
    /// The denied functions are the rowset functions that read a file on the server or a table on
    /// another server — and they matter more here than anywhere else, because this engine has no
    /// read-only mode underneath the Guard to refuse what the Guard lets through (ADR 0016).
    /// </remarks>
    public ReadOnlyPolicy Policy => MsSqlReadOnlyPolicy.Definition;

    /// <inheritdoc/>
    /// <remarks>
    /// The read-only <em>intent</em> is written into the connection string and the connection is
    /// left open; it is not a mode this Provider switches on, because the engine has none to
    /// switch. Measured on SQL Server 2022, a standalone instance accepts the keyword and then
    /// permits an <c>INSERT</c> through the same connection, so calling this a read-only mode would
    /// be a claim the engine does not back.
    /// <para>
    /// What it is for is the deployment where the keyword is a real boundary — an Always On
    /// readable secondary — and there the engine refuses a write itself. On a standalone instance
    /// the account's privileges are the boundary, and those belong to whoever wrote the connection
    /// string: this method passes that string through with the intent added and checks nothing
    /// about what it may do (ADR 0016).
    /// </para>
    /// </remarks>
    public async Task<DbConnection> CreateReadOnlyConnectionAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var intent = new SqlConnectionStringBuilder(connectionString)
        {
            ApplicationIntent = ApplicationIntent.ReadOnly,
        }.ConnectionString;

        return await ConnectionOpening.OpenAsync(
            () => new SqlConnection(intent),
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