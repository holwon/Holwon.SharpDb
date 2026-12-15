using System.Data.Common;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.Sqlite;

/// <summary>
/// The SQLite Engine's introspection SQL and engine facts, handed to the shared introspection module.
/// </summary>
/// <remarks>
/// The SQL stays in this Provider (ADR 0018): every read uses the pragma table-valued functions,
/// which accept bind parameters where the bare <c>PRAGMA</c> statements do not (ADR 0005). The
/// mappings carry SQLite's facts — its schema table for listings, the merged column and primary-key
/// read from <c>pragma_table_info</c>, synthesized foreign-key names with implicit referenced
/// columns, two-step index reads, and auto-increment derived from the key's shape.
/// </remarks>
internal static class SqliteIntrospection
{
    /// <summary>
    /// Lists the tables and views in the connection's database.
    /// </summary>
    /// <remarks>
    /// The schema table holds one row per object, and its <c>type</c> column already says which
    /// kind each one is. Objects whose names begin <c>sqlite_</c> belong to the engine rather than
    /// to the database — the bookkeeping tables behind <c>AUTOINCREMENT</c> and the statistics
    /// tables the query planner keeps — so they are left out. Measured: a database with an
    /// <c>AUTOINCREMENT</c> table lists <c>sqlite_sequence</c> unless this filter is applied.
    /// <para>
    /// The underscore is escaped. It is a single-character wildcard in <c>LIKE</c>, so the obvious
    /// pattern would also swallow a genuine table a user had happened to name <c>sqliteX…</c>.
    /// </para>
    /// </remarks>
    private const string ListTablesSql = """
        SELECT name, type
        FROM sqlite_schema
        WHERE type IN ('table', 'view') AND name NOT LIKE 'sqlite\_%' ESCAPE '\'
        ORDER BY name
        """;

    /// <summary>
    /// Lists the databases the connection can see.
    /// </summary>
    /// <remarks>
    /// The pragma's table-valued form is used throughout this Provider rather than the bare
    /// <c>PRAGMA</c> statement, because a bind parameter can be passed to the function form and
    /// cannot be passed to the statement form (ADR 0005).
    /// </remarks>
    private const string ListDatabasesSql = "SELECT name FROM pragma_database_list ORDER BY name";

    /// <summary>
    /// Finds the object a name refers to, and which kind it is, or nothing when there is none.
    /// </summary>
    /// <remarks>
    /// The existence question is answered here rather than by the pragmas below, because a pragma
    /// asked about a name that does not exist answers with no rows and no error — the same answer
    /// it gives for an object that exists and simply has nothing to report. The schema table is the
    /// one source that distinguishes the two, and it also carries the kind in the same row.
    /// <para>
    /// The name is matched case-insensitively, as the engine matches identifiers, so a caller may
    /// ask for <c>Users</c> and be given <c>users</c>. The engine's own objects are excluded, so the
    /// bookkeeping tables behind <c>AUTOINCREMENT</c> cannot be described as if they were the
    /// database's own. <c>COLLATE NOCASE</c> folds ASCII case only, which is the engine's own limit.
    /// </para>
    /// </remarks>
    private const string DescribeExistsSql = """
        SELECT type, name
        FROM sqlite_schema
        WHERE name = @table COLLATE NOCASE
          AND type IN ('table', 'view')
          AND name NOT LIKE 'sqlite\_%' ESCAPE '\'
        ORDER BY CASE WHEN name = @table THEN 0 ELSE 1 END, name
        LIMIT 1
        """;

    /// <summary>
    /// Reads one row per column, including the ordinal SQLite assigns the column inside the
    /// primary key (zero when the column is not part of it).
    /// </summary>
    /// <remarks>
    /// <c>pragma_table_info</c> reports ordinary columns only: a generated column is omitted, and
    /// this is left as the engine has it rather than widened to <c>pragma_table_xinfo</c>, whose
    /// added column would be reported for what no caller can see. The same statement supplies both
    /// the columns and the primary key, so the Provider reads them in one pass.
    /// </remarks>
    private const string DescribeColumnsSql = """
        SELECT name, cid, "type", "notnull", dflt_value, pk
        FROM pragma_table_info(@table)
        ORDER BY cid
        """;

    /// <summary>
    /// Reads the primary key's columns in key order on its own.
    /// </summary>
    /// <remarks>
    /// Kept as the standalone shape of the primary-key fact; the Provider normally reads it beside
    /// the columns from <see cref="DescribeColumnsSql"/> in one statement.
    /// </remarks>
    private const string DescribePrimaryKeySql = """
        SELECT name
        FROM pragma_table_info(@table)
        WHERE pk > 0
        ORDER BY pk
        """;

    /// <summary>
    /// Reads one row per column of every foreign key, grouped by the key's <c>id</c>.
    /// </summary>
    /// <remarks>
    /// SQLite names no foreign key, so the <c>id</c> it assigns groups the key's columns and is
    /// also what the Provider derives a name from. <c>to</c> is null where the key points at the
    /// parent's primary key without saying so.
    /// </remarks>
    private const string DescribeForeignKeysSql = """
        SELECT id, seq, "table", "from", "to", on_update, on_delete
        FROM pragma_foreign_key_list(@table)
        ORDER BY id, seq
        """;

    /// <summary>
    /// Reads one row per index that is not the one backing the primary key.
    /// </summary>
    /// <remarks>
    /// A primary key's index is excluded by origin rather than by name, because SQLite names it
    /// <c>sqlite_autoindex_…</c> only when it has to create one — an <c>INTEGER PRIMARY KEY</c>
    /// has no index row at all, while a composite or non-integer key does. The primary key is
    /// reported as its own member, so listing its index here would present one fact twice.
    /// </remarks>
    private const string DescribeIndexesSql = """
        SELECT name, "unique"
        FROM pragma_index_list(@table)
        WHERE origin <> 'pk'
        ORDER BY name
        """;

    /// <summary>
    /// Reads the column of every index that is not the primary key's, in index order.
    /// </summary>
    /// <remarks>
    /// The index name is passed to <c>pragma_index_info</c> from the <c>pragma_index_list</c> row
    /// beside it, so the two pragmas are joined rather than the Provider looping over names and
    /// quoting each one into a statement. A column that is an expression rather than a column name
    /// is reported with no name and is left out; an index of nothing but expressions therefore
    /// arrives with no columns.
    /// </remarks>
    private const string DescribeIndexColumnsSql = """
        SELECT il.name AS index_name, ii.name AS column_name
        FROM pragma_index_list(@table) AS il
        JOIN pragma_index_info(il.name) AS ii
        WHERE il.origin <> 'pk'
        ORDER BY il.name, ii.seqno
        """;

    /// <summary>
    /// The SQLite facts the shared introspection module runs on.
    /// </summary>
    internal static EngineIntrospection<string> Facts { get; } = new()
    {
        Sql = new IntrospectionSql(
            ListTables: ListTablesSql,
            ListDatabases: ListDatabasesSql,
            FindObject: DescribeExistsSql,
            ReadColumns: DescribeColumnsSql,
            ReadPrimaryKey: DescribePrimaryKeySql,
            ReadForeignKeys: DescribeForeignKeysSql,
            ReadIndexes: DescribeIndexesSql),
        BindLookupParameter = AddTableParameter,
        BindHandleParameter = AddTableParameter,
        MapTable = static reader => new TableInfo(
            Name: reader.GetString(0),
            Type: TableTypeOf(reader.GetString(1)),
            Comment: null),
        MapDatabase = static reader => reader.GetString(0),
        MapObject = static reader =>
        {
            var name = reader.GetString(1);
            return new IntrospectionTarget<string>(
                Handle: name,
                Name: name,
                Type: TableTypeOf(reader.GetString(0)),
                Comment: null);
        },
        MapColumn = static (reader, _) => ColumnOf(ReadColumnRow(reader)),
        MapPrimaryKeyColumn = static reader => reader.GetString(0),
        MapForeignKeyRow = static (reader, target) => new ForeignKeyRow(
            Name: $"fk_{target.Name}_{reader.GetInt32(0)}",
            LocalColumn: reader.GetString(3),
            ReferencedTable: reader.GetString(2),
            ReferencedColumn: IntrospectionText.ReadString(reader, 4),
            OnDeleteCode: reader.GetString(6),
            OnUpdateCode: reader.GetString(5)),
        MapIndexRow = static (reader, _) => new IndexRow(
            Name: reader.GetString(0),
            IsUnique: reader.GetInt32(1) != 0,
            Column: null),
        FoldName = NameFolding.Preserve,
        NormalizeObjectComment = static (comment, type) =>
            IntrospectionText.ObjectComment(comment, type, ignoredViewComment: null),
        NormalizeColumnComment = IntrospectionText.Comment,
        DeleteActions = ReferentialActionCodeTable.Standard,
        UpdateActions = ReferentialActionCodeTable.Standard,
        AdjustColumns = static (columns, primaryKey) => columns
            .Select(column => column with
            {
                IsAutoIncrement = primaryKey.Count == 1
                    && column.Name == primaryKey[0]
                    && column.DataType.Equals("INTEGER", StringComparison.OrdinalIgnoreCase),
            })
            .ToArray(),
        ReadColumnsAndPrimaryKeyCustom = ReadColumnsAndPrimaryKeyAsync,
        ReadIndexesCustom = ReadIndexesAsync,
    };

    /// <summary>
    /// Reads whether a cell names a view or a base table.
    /// </summary>
    /// <param name="reported">The schema table's type text.</param>
    /// <returns>The schema model's object kind.</returns>
    private static TableType TableTypeOf(string reported) =>
        reported.Equals("view", StringComparison.OrdinalIgnoreCase)
            ? TableType.View
            : TableType.Table;

    /// <summary>
    /// A column as SQLite describes it, before the Provider has judged what it means.
    /// </summary>
    /// <param name="Name">The column's name.</param>
    /// <param name="Ordinal">The column's 1-based position in the declaration order.</param>
    /// <param name="DataType">The declared type, which may be the empty string.</param>
    /// <param name="IsNullable">Whether the column accepts null.</param>
    /// <param name="DefaultValue">The default expression's text, or <see langword="null"/>.</param>
    /// <param name="KeyOrder">
    /// The column's one-based position in the primary key, or zero when it is not part of it.
    /// </param>
    /// <remarks>
    /// Autoincrement is left out deliberately: it cannot be judged a column at a time, because
    /// whether SQLite generates a key's value depends on the key being one column as much as on
    /// that column's declared type. This record carries what the engine said; the meaning is
    /// decided once the whole table is in hand.
    /// </remarks>
    private sealed record ColumnRow(
        string Name,
        int Ordinal,
        string DataType,
        bool IsNullable,
        string? DefaultValue,
        int KeyOrder);

    /// <summary>
    /// Reads one <c>pragma_table_info</c> row into SQLite's column record.
    /// </summary>
    /// <param name="reader">The reader positioned on a row.</param>
    /// <returns>The column as the engine reported it.</returns>
    private static ColumnRow ReadColumnRow(DbDataReader reader) => new(
        Name: reader.GetString(0),
        Ordinal: reader.GetInt32(1) + 1,
        DataType: reader.GetString(2),
        IsNullable: reader.GetInt32(3) == 0,
        DefaultValue: IntrospectionText.ReadString(reader, 4),
        KeyOrder: reader.GetInt32(5));

    /// <summary>
    /// Maps SQLite's column record into the Schema model, leaving autoincrement for the key-shape
    /// adjustment that runs once the whole table is known.
    /// </summary>
    /// <param name="row">The column as SQLite reported it.</param>
    /// <returns>The column as the Schema model carries it before key adjustment.</returns>
    private static ColumnInfo ColumnOf(ColumnRow row) => new(
        row.Name,
        row.Ordinal,
        row.DataType,
        row.IsNullable,
        row.DefaultValue,
        IsAutoIncrement: false,
        Comment: null);

    /// <summary>
    /// Reads a table's columns and primary key from the one <c>pragma_table_info</c> statement.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="tableName">The table's name as the engine spells it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The columns in declaration order and the primary key's column names in key order.
    /// </returns>
    /// <remarks>
    /// The primary key is a sequence rather than a set, because a composite key's order is part of
    /// the key. SQLite reports a column's position within the key in the same row as its own
    /// ordinal — key position one belongs to the first key column, which is usually but not
    /// necessarily the first column of the table — so the key is ordered by that position.
    /// </remarks>
    private static async Task<ColumnsAndPrimaryKey> ReadColumnsAndPrimaryKeyAsync(
        DbConnection connection,
        string tableName,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = DescribeColumnsSql;
        AddTableParameter(command, tableName);

        var rows = new List<ColumnRow>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(ReadColumnRow(reader));
        }

        var key = rows.Where(row => row.KeyOrder > 0).OrderBy(row => row.KeyOrder).ToArray();
        return new ColumnsAndPrimaryKey(
            Columns: rows.Select(ColumnOf).ToArray(),
            PrimaryKey: key.Select(row => row.Name).ToArray());
    }

    /// <summary>
    /// Reads a table's indexes through SQLite's two pragma statements, excluding the one backing
    /// the primary key.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="tableName">The table's name as the engine spells it.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>One entry per index, ordered by name.</returns>
    /// <remarks>
    /// The index list supplies the names and uniqueness; the second statement joins
    /// <c>pragma_index_info</c> to that list for the columns. A column that is an expression rather
    /// than a column name is reported with no name and is left out, so an index of nothing but
    /// expressions arrives with no columns. The expression's text is deliberately not recovered
    /// from the <c>CREATE INDEX</c> statement: it is the engine's, not a column name a caller could
    /// write in a query.
    /// </remarks>
    private static async Task<IReadOnlyList<IndexInfo>> ReadIndexesAsync(
        DbConnection connection,
        string tableName,
        CancellationToken cancellationToken)
    {
        var indexes = new List<(string Name, bool IsUnique)>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = DescribeIndexesSql;
            AddTableParameter(command, tableName);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                indexes.Add((reader.GetString(0), reader.GetInt32(1) != 0));
            }
        }

        var columns = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = DescribeIndexColumnsSql;
            AddTableParameter(command, tableName);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (reader.IsDBNull(1))
                {
                    continue;
                }

                var index = reader.GetString(0);
                if (!columns.TryGetValue(index, out var names))
                {
                    names = [];
                    columns[index] = names;
                }

                names.Add(reader.GetString(1));
            }
        }

        return indexes
            .Select(index => new IndexInfo(
                index.Name,
                index.IsUnique,
                columns.TryGetValue(index.Name, out var names) ? names : []))
            .ToArray();
    }

    /// <summary>
    /// Binds a table or view name to the parameter every describe statement names it by.
    /// </summary>
    /// <param name="command">The command to bind to.</param>
    /// <param name="tableName">The name to bind.</param>
    private static void AddTableParameter(DbCommand command, string tableName)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@table";
        parameter.Value = tableName;
        command.Parameters.Add(parameter);
    }
}
