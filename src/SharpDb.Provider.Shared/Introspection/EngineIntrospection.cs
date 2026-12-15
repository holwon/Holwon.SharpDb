using System.Data.Common;
using SharpDb.Abstractions.Schema;

namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// One engine's complete report to the shared introspection module: its SQL, its row mappings and
/// its engine facts. The shared module owns the orchestration; this record holds only what differs
/// between engines.
/// </summary>
/// <typeparam name="THandle">
/// The engine's catalog handle: a catalog-spelled name, an object id, or whatever the engine's
/// child statements bind to identify the looked-up object.
/// </typeparam>
internal sealed record EngineIntrospection<THandle>
{
    /// <summary>
    /// The engine's introspection statements.
    /// </summary>
    public required IntrospectionSql Sql { get; init; }

    /// <summary>
    /// Builds a command for the given connection. Defaults to the connection's own factory; engines
    /// whose command carries extra settings (Oracle's bind-by-name and LONG fetch size) supply one.
    /// </summary>
    public Func<DbConnection, DbCommand> CreateCommand { get; init; } = static connection =>
        connection.CreateCommand();

    /// <summary>
    /// Binds the caller-supplied name to the object-lookup statement's parameter.
    /// </summary>
    public required Action<DbCommand, string> BindLookupParameter { get; init; }

    /// <summary>
    /// Binds the lookup's handle to the child statements' parameters. Engines whose statements
    /// differ per phase override the specific binder below.
    /// </summary>
    public required Action<DbCommand, THandle> BindHandleParameter { get; init; }

    /// <summary>
    /// Binds the handle for the column statement, when it differs from <see cref="BindHandleParameter"/>.
    /// </summary>
    public Action<DbCommand, THandle>? BindColumnsParameter { get; init; }

    /// <summary>
    /// Binds the handle for the primary-key statement, when it differs from <see cref="BindHandleParameter"/>.
    /// </summary>
    public Action<DbCommand, THandle>? BindPrimaryKeyParameter { get; init; }

    /// <summary>
    /// Binds the handle for the foreign-key statement, when it differs from <see cref="BindHandleParameter"/>.
    /// </summary>
    public Action<DbCommand, THandle>? BindForeignKeysParameter { get; init; }

    /// <summary>
    /// Binds the handle for the index statement, when it differs from <see cref="BindHandleParameter"/>
    /// — for example an engine whose index statement repeats the handle in several positional parameters.
    /// </summary>
    public Action<DbCommand, THandle>? BindIndexesParameter { get; init; }

    /// <summary>
    /// Maps one table listing row.
    /// </summary>
    public required Func<DbDataReader, TableInfo> MapTable { get; init; }

    /// <summary>
    /// Maps one database listing row to the database's name.
    /// </summary>
    public required Func<DbDataReader, string> MapDatabase { get; init; }

    /// <summary>
    /// Maps the object-lookup row to its handle, reported name, kind and comment.
    /// </summary>
    public required Func<DbDataReader, IntrospectionTarget<THandle>> MapObject { get; init; }

    /// <summary>
    /// Maps one column row. The target is supplied for engines whose mapping depends on the object's
    /// kind or name (SQL Server suppresses identity on views).
    /// </summary>
    public required Func<DbDataReader, IntrospectionTarget<THandle>, ColumnInfo> MapColumn { get; init; }

    /// <summary>
    /// Maps one primary-key row to its column name.
    /// </summary>
    public required Func<DbDataReader, string> MapPrimaryKeyColumn { get; init; }

    /// <summary>
    /// Maps one foreign-key row. The target is supplied for engines that synthesize a constraint
    /// name from the table name and row id (SQLite).
    /// </summary>
    public required Func<DbDataReader, IntrospectionTarget<THandle>, ForeignKeyRow> MapForeignKeyRow { get; init; }

    /// <summary>
    /// Maps one index row. The target is supplied for engines whose mapping depends on the object.
    /// </summary>
    public required Func<DbDataReader, IntrospectionTarget<THandle>, IndexRow> MapIndexRow { get; init; }

    /// <summary>
    /// Folds catalog names into reported names. Defaults to preserving the catalog spelling.
    /// </summary>
    public Func<string, string> FoldName { get; init; } = NameFolding.Preserve;

    /// <summary>
    /// Normalises an object comment with the engine's rule.
    /// </summary>
    public required Func<string?, TableType, string?> NormalizeObjectComment { get; init; }

    /// <summary>
    /// Normalises a column comment with the engine's rule.
    /// </summary>
    public required Func<string?, string?> NormalizeColumnComment { get; init; }

    /// <summary>
    /// Decodes the catalog's delete-action codes.
    /// </summary>
    public required ReferentialActionCodeTable DeleteActions { get; init; }

    /// <summary>
    /// Decodes the catalog's update-action codes, or <see langword="null"/> when the engine has no
    /// update rule to read (Oracle), in which case every foreign key reports
    /// <see cref="ForeignKeyAction.NoAction"/>.
    /// </summary>
    public ReferentialActionCodeTable? UpdateActions { get; init; }

    /// <summary>
    /// Reorders or filters the table listing after mapping and normalisation, for engines whose SQL
    /// cannot order by the reported name (Oracle, Db2).
    /// </summary>
    public Func<IReadOnlyList<TableInfo>, IReadOnlyList<TableInfo>>? TransformTables { get; init; }

    /// <summary>
    /// Deduplicates or orders the database listing after mapping and normalisation, for engines whose
    /// SQL cannot express it (Oracle).
    /// </summary>
    public Func<IReadOnlyList<string>, IReadOnlyList<string>>? TransformDatabases { get; init; }

    /// <summary>
    /// Computes or adjusts columns after the primary key is known, for engines whose auto-increment
    /// fact is derived from the key (SQLite).
    /// </summary>
    public Func<IReadOnlyList<ColumnInfo>, IReadOnlyList<string>, IReadOnlyList<ColumnInfo>>? AdjustColumns { get; init; }

    /// <summary>
    /// Reads columns and the primary key together when one statement supplies both, such as SQLite's
    /// <c>pragma_table_info</c>. When set, it replaces the standard two reads; name folding, comment
    /// normalisation and column adjustment still run on what it returns.
    /// </summary>
    public Func<DbConnection, THandle, CancellationToken, Task<ColumnsAndPrimaryKey>>? ReadColumnsAndPrimaryKeyCustom { get; init; }

    /// <summary>
    /// Reads indexes when one query cannot supply them, such as SQLite's two-step pragma read.
    /// When set, it replaces the standard single-query read and grouping.
    /// </summary>
    public Func<DbConnection, THandle, CancellationToken, Task<IReadOnlyList<IndexInfo>>>? ReadIndexesCustom { get; init; }
}
