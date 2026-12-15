using System.Data.Common;
using Oracle.ManagedDataAccess.Client;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.Oracle;

/// <summary>
/// The Oracle Engine's introspection SQL and engine facts, handed to the shared introspection module.
/// </summary>
/// <remarks>
/// The SQL stays in this Provider: it reads the <c>ALL_*</c> dictionary views rather than the
/// <c>DBA_*</c> ones, so an account needs no privilege beyond the <c>SELECT</c> it already has, and
/// the connection's own schema is the scope (ADR 0014). The mappings carry Oracle's facts — names
/// folded before client-side ordering, grouping and deduplication, declared types reassembled from
/// the dictionary's separate columns, <c>DATA_DEFAULT</c> read from a <c>LONG</c> and trimmed, no
/// column comments, and delete-only referential actions because Oracle has no <c>ON UPDATE</c> rule
/// to read.
/// </remarks>
internal static class OracleIntrospection
{
    /// <summary>
    /// Lists the tables and views the connection's own schema holds.
    /// </summary>
    /// <remarks>
    /// <c>ALL_TAB_COMMENTS</c> is what is read, and both halves of that are measured rather than
    /// assumed. It carries a table's and a view's comment — <c>ALL_TABLES</c> and <c>ALL_VIEWS</c>
    /// have no comment column at all (<c>ORA-00904</c>) — and its <c>TABLE_TYPE</c> says which kind
    /// each object is, so the two facts arrive in one read instead of a union of two views that
    /// each know only one of them. A view is not a table in the dictionary: measured,
    /// <c>ALL_TABLES</c> answers nothing for the seeded view, which is why reading one view is
    /// enough here where reading the two table-catalogue views would not be.
    /// </remarks>
    private const string ListTablesSql = """
        SELECT table_name, table_type, comments
        FROM all_tab_comments
        WHERE owner = USER
        """;

    /// <summary>
    /// Lists the schemas whose objects this connection can see, plus its own.
    /// </summary>
    /// <remarks>
    /// Oracle's nearest thing to a database listing is the set of owners the dictionary exposes.
    /// The connection's own schema is added explicitly, because a schema holding no table and no
    /// view would otherwise not appear — and the connection is bound to it, which is the one fact
    /// the listing exists to convey.
    /// </remarks>
    private const string ListDatabasesSql = """
        SELECT owner FROM all_tab_comments
        UNION
        SELECT USER FROM dual
        """;

    /// <summary>
    /// Finds the object a name refers to, and which kind it is, or nothing when there is none.
    /// </summary>
    /// <remarks>
    /// The name is matched the way the engine matches an identifier, which is two comparisons
    /// rather than one: a caller writing <c>users</c> reaches the object Oracle stored as
    /// <c>USERS</c> because an unquoted identifier is folded to upper case, and a caller writing a
    /// quoted name reaches only the object spelled exactly that way. An exact match outranks a
    /// folded one, because a caller who spelled the name the catalogue's way meant that object.
    /// </remarks>
    private const string DescribeExistsSql = """
        SELECT * FROM (
            SELECT table_name, table_type, comments
            FROM all_tab_comments
            WHERE owner = USER AND table_name IN (:name, UPPER(:name))
            ORDER BY CASE WHEN table_name = :name THEN 0 ELSE 1 END, table_name
        ) WHERE ROWNUM = 1
        """;

    /// <summary>
    /// Reads one row per column, in declaration order.
    /// </summary>
    /// <remarks>
    /// <c>ALL_TAB_COLUMNS</c> already excludes hidden columns, so what it lists is what
    /// <c>SELECT *</c> returns. <c>DATA_DEFAULT</c> is read directly and never wrapped in a
    /// function: measured, it is a <c>LONG</c> column and any call around it fails with
    /// <c>ORA-00932</c>. The declared type is reassembled here because the dictionary splits it
    /// across several columns.
    /// </remarks>
    private const string DescribeColumnsSql = """
        SELECT column_name, column_id, data_type, data_length, data_precision, data_scale,
               char_length, nullable, data_default, identity_column
        FROM all_tab_columns
        WHERE owner = USER AND table_name = :table_name
        ORDER BY column_id
        """;

    /// <summary>
    /// Reads the primary key's columns in key order.
    /// </summary>
    /// <remarks>
    /// <c>POSITION</c> is the key's order rather than the table's, so a composite key declared
    /// <c>(b, a)</c> arrives as <c>b, a</c> even though the columns are declared the other way
    /// round.
    /// </remarks>
    private const string DescribePrimaryKeySql = """
        SELECT cc.column_name
        FROM all_constraints c
        JOIN all_cons_columns cc
          ON cc.owner = c.owner AND cc.constraint_name = c.constraint_name
        WHERE c.owner = USER AND c.table_name = :table_name AND c.constraint_type = 'P'
        ORDER BY cc.position
        """;

    /// <summary>
    /// Reads one row per column of every foreign key, with its target and its delete rule.
    /// </summary>
    /// <remarks>
    /// Oracle names the parent constraint rather than the parent table, so the target is reached by
    /// joining the referenced constraint back to <c>ALL_CONSTRAINTS</c>. The two column lists are
    /// paired by <c>POSITION</c>, which is what keeps a composite key's second local column
    /// pointing at the second referenced one.
    /// <para>
    /// There is no update rule to read, and none is invented: Oracle has no <c>ON UPDATE</c>
    /// referential action at all — declaring one is <c>ORA-00905</c> — and the dictionary has no
    /// column for one, so every key reports <c>NoAction</c>.
    /// </para>
    /// </remarks>
    private const string DescribeForeignKeysSql = """
        SELECT c.constraint_name,
               rc.table_name AS referenced_table,
               cc.column_name AS local_column,
               rcc.column_name AS referenced_column,
               c.delete_rule,
               cc.position
        FROM all_constraints c
        JOIN all_cons_columns cc
          ON cc.owner = c.owner AND cc.constraint_name = c.constraint_name
        JOIN all_constraints rc
          ON rc.owner = c.r_owner AND rc.constraint_name = c.r_constraint_name
        JOIN all_cons_columns rcc
          ON rcc.owner = rc.owner AND rcc.constraint_name = rc.constraint_name
         AND rcc.position = cc.position
        WHERE c.owner = USER AND c.table_name = :table_name AND c.constraint_type = 'R'
        ORDER BY c.constraint_name, cc.position
        """;

    /// <summary>
    /// Reads one row per indexed column of every index except the one backing the primary key.
    /// </summary>
    /// <remarks>
    /// The exclusion is the catalogue's own answer rather than a guess from the index's name: a
    /// primary key constraint records the index it is backed by in <c>INDEX_NAME</c>, and that is
    /// what is filtered out. Oracle names such an index after the constraint when one was named and
    /// after nothing in particular when it was not, so a name-based rule would miss half the cases.
    /// <para>
    /// A column of an index may be an expression, which has no column name; it is dropped, so an
    /// index of nothing but expressions arrives with no columns — the same answer the other engines
    /// give.
    /// </para>
    /// </remarks>
    private const string DescribeIndexesSql = """
        SELECT i.index_name, i.uniqueness, ic.column_name, ic.column_position
        FROM all_indexes i
        JOIN all_ind_columns ic
          ON ic.index_owner = i.owner AND ic.index_name = i.index_name
        WHERE i.table_owner = USER AND i.table_name = :table_name
          AND i.index_name NOT IN (
              SELECT c.index_name
              FROM all_constraints c
              WHERE c.owner = USER AND c.table_name = :table_name
                AND c.constraint_type = 'P' AND c.index_name IS NOT NULL
          )
        ORDER BY i.index_name, ic.column_position
        """;

    /// <summary>
    /// The catalogue's delete rules, matched exactly as Oracle reports them. An unrecognised rule
    /// fails loudly rather than silently becoming <see cref="ForeignKeyAction.NoAction"/>.
    /// </summary>
    private static readonly ReferentialActionCodeTable DeleteActionsTable =
        ReferentialActionCodeTable.ForCodes(
            StringComparer.Ordinal,
            parameterName: "rule",
            message: "Oracle reported a foreign key delete rule this Provider does not know.",
            ("NO ACTION", ForeignKeyAction.NoAction),
            ("CASCADE", ForeignKeyAction.Cascade),
            ("SET NULL", ForeignKeyAction.SetNull));

    /// <summary>
    /// The Oracle facts the shared introspection module runs on.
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
        CreateCommand = CommandFor,
        BindLookupParameter = AddNameParameter,
        BindHandleParameter = AddTableParameter,
        MapTable = static reader => new TableInfo(
            Name: reader.GetString(0),
            Type: TableTypeOf(reader.GetString(1)),
            Comment: IntrospectionText.ReadString(reader, 2)),
        MapDatabase = static reader => reader.GetString(0),
        MapObject = static reader =>
        {
            var stored = reader.GetString(0);
            return new IntrospectionTarget<string>(
                Handle: stored,
                Name: stored,
                Type: TableTypeOf(reader.GetString(1)),
                Comment: IntrospectionText.ReadString(reader, 2));
        },
        MapColumn = static (reader, _) => new ColumnInfo(
            Name: reader.GetString(0),
            Ordinal: reader.GetInt32(1),
            DataType: DeclaredType(reader),
            IsNullable: reader.GetString(7).Equals("Y", StringComparison.Ordinal),
            DefaultValue: IntrospectionText.TrimmedEmptyText(IntrospectionText.ReadString(reader, 8)),
            IsAutoIncrement: reader.GetString(9).Equals("YES", StringComparison.Ordinal),
            Comment: null),
        MapPrimaryKeyColumn = static reader => reader.GetString(0),
        MapForeignKeyRow = static (reader, _) => new ForeignKeyRow(
            Name: reader.GetString(0),
            LocalColumn: reader.GetString(2),
            ReferencedTable: reader.GetString(1),
            ReferencedColumn: reader.GetString(3),
            OnDeleteCode: reader.GetString(4),

            // Oracle has no ON UPDATE referential action, so there is no rule to report; the
            // shared module reports NoAction when UpdateActions is null (ADR 0014).
            OnUpdateCode: string.Empty),
        MapIndexRow = static (reader, _) => new IndexRow(
            Name: reader.GetString(0),
            IsUnique: reader.GetString(1).Equals("UNIQUE", StringComparison.Ordinal),
            Column: IntrospectionText.ReadString(reader, 2)),
        FoldName = NameFolding.FoldUppercaseUnquoted,
        NormalizeObjectComment = static (comment, _) => IntrospectionText.Comment(comment),
        NormalizeColumnComment = IntrospectionText.Comment,
        DeleteActions = DeleteActionsTable,
        UpdateActions = null,
        TransformTables = static tables => tables
            .OrderBy(table => table.Name, StringComparer.Ordinal)
            .ToArray(),
        TransformDatabases = static databases => databases
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray(),
    };

    /// <summary>
    /// Reads whether a cell names a view or a base table.
    /// </summary>
    /// <param name="reported">The catalog's type text.</param>
    /// <returns>The schema model's object kind.</returns>
    private static TableType TableTypeOf(string reported) =>
        reported.Equals("VIEW", StringComparison.OrdinalIgnoreCase)
            ? TableType.View
            : TableType.Table;

    /// <summary>
    /// Reassembles a column's declared type from the columns the dictionary splits it across.
    /// </summary>
    /// <param name="reader">The reader positioned on a column's row.</param>
    /// <returns>The declaration, as a caller would write it.</returns>
    /// <remarks>
    /// Oracle keeps the base type in one column and its length, precision and scale in others, so
    /// the declaration is put back together here. Only the types that carry a size are given one:
    /// a <c>DATE</c> has no length to report, and reporting the storage width of one would be a
    /// fact about Oracle's internals rather than about the column.
    /// </remarks>
    private static string DeclaredType(DbDataReader reader)
    {
        var type = reader.GetString(2);
        var precision = IntegerAt(reader, 4);
        var scale = IntegerAt(reader, 5);
        var characterLength = IntegerAt(reader, 6);

        return type switch
        {
            "NUMBER" when precision is > 0 && scale is > 0 => $"{type}({precision},{scale})",
            "NUMBER" when precision is > 0 => $"{type}({precision})",
            "CHAR" or "VARCHAR2" or "NCHAR" or "NVARCHAR2" => $"{type}({characterLength})",
            "RAW" => $"{type}({IntegerAt(reader, 3)})",
            _ => type,
        };
    }

    /// <summary>
    /// Reads a nullable numeric column.
    /// </summary>
    /// <param name="reader">The reader positioned on a row.</param>
    /// <param name="ordinal">The column's position in the row.</param>
    /// <returns>The value, or <see langword="null"/> when the column is null.</returns>
    private static int? IntegerAt(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal));

    /// <summary>
    /// Binds the name a caller asked for.
    /// </summary>
    /// <param name="command">The command to bind to.</param>
    /// <param name="tableName">The name the caller asked for.</param>
    private static void AddNameParameter(DbCommand command, string tableName)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = "name";
        parameter.Value = tableName;

        command.Parameters.Add(parameter);
    }

    /// <summary>
    /// Creates a command that binds by name and fetches <c>LONG</c> values whole.
    /// </summary>
    /// <param name="connection">The connection the command belongs to.</param>
    /// <returns>The command, ready for a statement with named placeholders.</returns>
    /// <remarks>
    /// Measured, and each for a different reason.
    /// <para>
    /// <c>BindByName</c>: this Driver binds by position unless told otherwise, and a statement that
    /// names a placeholder more than once — which the name lookup does, so that a caller's spelling
    /// and the catalogue's can be tried together — cannot bind positionally at all. The connection
    /// is set the same way when it is opened; setting it here too keeps a command correct however it
    /// was reached, and is cheap.
    /// </para>
    /// <para>
    /// <c>InitialLONGFetchSize</c>: it defaults to zero, which means a <c>LONG</c> column is
    /// fetched empty. Measured: <c>ALL_TAB_COLUMNS.DATA_DEFAULT</c> is a <c>LONG</c>, so a column's
    /// default read back as null until this was set to fetch the whole value.
    /// </para>
    /// </remarks>
    private static DbCommand CommandFor(DbConnection connection)
    {
        var command = (OracleCommand)connection.CreateCommand();
        command.BindByName = true;
        command.InitialLONGFetchSize = -1;

        return command;
    }

    /// <summary>
    /// Binds the name the catalogue holds.
    /// </summary>
    /// <param name="command">The command to bind to.</param>
    /// <param name="tableName">The name the catalogue holds.</param>
    /// <remarks>
    /// The name is <c>table_name</c> rather than <c>table</c>, because <c>TABLE</c> is an Oracle
    /// reserved word and a bind variable may not be named after one — measured, <c>:table</c> is
    /// <c>ORA-01745</c>.
    /// </remarks>
    private static void AddTableParameter(DbCommand command, string tableName)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = "table_name";
        parameter.Value = tableName;

        command.Parameters.Add(parameter);
    }
}
