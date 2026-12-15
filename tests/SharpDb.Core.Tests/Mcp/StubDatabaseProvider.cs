using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using SharpDb.Abstractions;
using SharpDb.Abstractions.Schema;

namespace SharpDb.Core.Tests.Mcp;

/// <summary>
/// A Provider that answers from fixed data, so the MCP surface can be exercised without a database.
/// </summary>
/// <remarks>
/// This is a test double, not a second implementation: it exists so the MCP seam can be tested for
/// the thing it is responsible for — the tools the client sees, and the shape of what they answer —
/// while the real introspection stays covered by the Provider's own tests, where a real database
/// is available. It records how often it was asked, so a test can tell whether a call reached the
/// Provider at all.
/// </remarks>
internal sealed class StubDatabaseProvider : IDatabaseProvider
{
    /// <summary>
    /// The tables every listing reports, in the order the Provider returns them.
    /// </summary>
    internal static readonly IReadOnlyList<TableInfo> Tables =
    [
        new("users", TableType.Table, "User accounts"),
        new("active_users", TableType.View, null),
    ];

    /// <summary>
    /// The databases every listing reports.
    /// </summary>
    internal static readonly IReadOnlyList<string> Databases = ["main"];

    /// <summary>
    /// The structure reported for the one table the double can describe.
    /// </summary>
    /// <remarks>
    /// It carries one of everything the model can hold — a comment, an auto-increment column, a
    /// default, a foreign key with two different actions, and an index — so the shape the Tool
    /// publishes is exercised whole rather than one field at a time. It is also deliberately
    /// coherent: the foreign key's local column is a column of the table, as it would have to be in
    /// a real database.
    /// </remarks>
    internal static readonly TableSchema Users = new(
        Name: "users",
        Type: TableType.Table,
        Comment: "User accounts",
        Columns:
        [
            new ColumnInfo("id", 1, "INTEGER", IsNullable: false, DefaultValue: null, IsAutoIncrement: true, Comment: null),
            new ColumnInfo("org_id", 2, "INTEGER", IsNullable: false, DefaultValue: null, IsAutoIncrement: false, Comment: null),
            new ColumnInfo("name", 3, "TEXT", IsNullable: false, DefaultValue: null, IsAutoIncrement: false, Comment: "Full name"),
            new ColumnInfo("role", 4, "TEXT", IsNullable: false, DefaultValue: "'member'", IsAutoIncrement: false, Comment: null),
        ],
        PrimaryKey: ["id"],
        ForeignKeys:
        [
            new ForeignKeyInfo("fk_users_org", ["org_id"], "orgs", ["id"], ForeignKeyAction.Cascade, ForeignKeyAction.NoAction),
        ],
        Indexes:
        [
            new IndexInfo("idx_users_name", IsUnique: false, Columns: ["name"]),
        ]);

    /// <summary>
    /// The Provider's read-only connection factory, which tests replace to inject a failure.
    /// </summary>
    private readonly Func<CancellationToken, Task<DbConnection>> _openConnection;

    /// <summary>
    /// How the Provider answers a table listing, which tests replace to inject a failure.
    /// </summary>
    private readonly Func<DbConnection, CancellationToken, Task<IReadOnlyList<TableInfo>>> _listTables;

    /// <summary>
    /// How the Provider describes one table, which tests replace to inject a failure.
    /// </summary>
    private readonly Func<DbConnection, string, CancellationToken, Task<TableSchema?>> _describeTable;

    /// <summary>
    /// How the Provider lists databases, which tests replace to inject a failure.
    /// </summary>
    private readonly Func<DbConnection, CancellationToken, Task<IReadOnlyList<string>>> _listDatabases;

    /// <summary>
    /// How often a call asked the Provider for a connection.
    /// </summary>
    private int _openAttempts;

    /// <summary>
    /// How many of the default double's connections have been disposed.
    /// </summary>
    private int _disposedConnections;

    /// <summary>
    /// Creates a Provider that answers from the fixed data, with any operation replaceable so a
    /// test can make it fail on demand.
    /// </summary>
    /// <param name="openConnection">Replaces the connection factory, or <see langword="null"/> to keep the default.</param>
    /// <param name="listTables">Replaces the table listing, or <see langword="null"/> to keep the default.</param>
    /// <param name="describeTable">Replaces the table description, or <see langword="null"/> to keep the default.</param>
    /// <param name="listDatabases">Replaces the database listing, or <see langword="null"/> to keep the default.</param>
    internal StubDatabaseProvider(
        Func<CancellationToken, Task<DbConnection>>? openConnection = null,
        Func<DbConnection, CancellationToken, Task<IReadOnlyList<TableInfo>>>? listTables = null,
        Func<DbConnection, string, CancellationToken, Task<TableSchema?>>? describeTable = null,
        Func<DbConnection, CancellationToken, Task<IReadOnlyList<string>>>? listDatabases = null)
    {
        _openConnection = openConnection ?? OpenDefault;
        _listTables = listTables ?? ((_, _) => Task.FromResult(Tables));
        _describeTable = describeTable ?? ((_, tableName, _) => Task.FromResult(
            string.Equals(tableName, Users.Name, StringComparison.Ordinal) ? Users : null));
        _listDatabases = listDatabases ?? ((_, _) => Task.FromResult(Databases));
    }

    /// <summary>
    /// How often a call asked the Provider for a connection.
    /// </summary>
    /// <remarks>
    /// A refusal that happens before the connection opens leaves this at zero, which is how a
    /// test tells a refusal ahead of the database from a failure of the database itself.
    /// </remarks>
    internal int OpenAttempts => Volatile.Read(ref _openAttempts);

    /// <summary>
    /// How many connections returned by the default factory were disposed.
    /// </summary>
    internal int DisposedConnections => Volatile.Read(ref _disposedConnections);

    /// <inheritdoc/>
    public string Type => "stub";

    /// <inheritdoc/>
    /// <remarks>
    /// The shared generic policy: the double answers no database, and the Guard under test is the
    /// real one, so it is given the same data the two production engines declare.
    /// </remarks>
    public ReadOnlyPolicy Policy => SharedReadOnlyPolicy.Generic;

    /// <inheritdoc/>
    public Task<DbConnection> CreateReadOnlyConnectionAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _openAttempts);

        return _openConnection(cancellationToken);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<TableInfo>> ListTablesAsync(
        DbConnection connection,
        CancellationToken cancellationToken) => _listTables(connection, cancellationToken);

    /// <inheritdoc/>
    public Task<TableSchema?> DescribeTableAsync(
        DbConnection connection,
        string tableName,
        CancellationToken cancellationToken) => _describeTable(connection, tableName, cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> ListDatabasesAsync(
        DbConnection connection,
        CancellationToken cancellationToken) => _listDatabases(connection, cancellationToken);

    /// <summary>
    /// Creates the default connection, closed and never opened, since the double answers no
    /// statement.
    /// </summary>
    /// <param name="cancellationToken">Ignored, because opening is instant.</param>
    /// <returns>The connection, which reports its disposal to the fixture.</returns>
    private Task<DbConnection> OpenDefault(CancellationToken cancellationToken) =>
        Task.FromResult<DbConnection>(new StubDbConnection(
            () => Interlocked.Increment(ref _disposedConnections)));

    /// <summary>
    /// A connection with no backing store, since the double never runs a statement on it.
    /// </summary>
    internal sealed class StubDbConnection(Action? onDispose = null) : DbConnection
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
        public override ConnectionState State { get; }

        /// <inheritdoc/>
        public override void ChangeDatabase(string databaseName) { }

        /// <inheritdoc/>
        public override void Close() { }

        /// <inheritdoc/>
        public override void Open() { }

        /// <inheritdoc/>
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
            throw new NotSupportedException("The double runs no transactions.");

        /// <inheritdoc/>
        protected override DbCommand CreateDbCommand() =>
            throw new NotSupportedException("The double runs no statements.");

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                onDispose?.Invoke();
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
}
