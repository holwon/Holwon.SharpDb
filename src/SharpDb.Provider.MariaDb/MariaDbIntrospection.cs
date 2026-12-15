using System.Data.Common;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.MariaDb;

/// <summary>
/// The MariaDB Engine's introspection SQL and engine facts, handed to the shared introspection
/// module.
/// </summary>
/// <remarks>
/// The SQL stays in this Provider (ADR 0018): <c>INFORMATION_SCHEMA</c> queries scoped by
/// <c>DATABASE()</c> cover exactly the connection's own database (ADR 0009), and MariaDB keeps its
/// own statements rather than sharing MySQL's even where their text currently coincides. The
/// mappings carry MariaDB's facts — <c>COLUMN_TYPE</c> as the declared type, <c>EXTRA</c> holding
/// <c>auto_increment</c>, <c>NON_UNIQUE</c> inverted into a uniqueness flag, the view-kind literal
/// <c>VIEW</c> in <c>TABLE_COMMENT</c> that is not a comment, and the literal <c>NULL</c> text in
/// <c>COLUMN_DEFAULT</c> that means no default — so the shared module can assemble the same Schema
/// model without knowing any of them. The standard action table keeps <c>RESTRICT</c> and <c>NO
/// ACTION</c> apart: measured on MariaDB 11.4, an explicit <c>ON UPDATE RESTRICT</c> reads back
/// <c>RESTRICT</c> and an explicit <c>ON UPDATE NO ACTION</c> reads back <c>NO ACTION</c>; what
/// differs from MySQL is only the action an omitted clause reports, and the shared schema declares
/// its rules explicitly so no engine's default reaches this mapping.
/// </remarks>
internal static class MariaDbIntrospection
{
    /// <summary>
    /// Lists the tables and views in the connection's own database.
    /// </summary>
    /// <remarks>
    /// <c>DATABASE()</c> is the schema the connection selected, so the listing covers exactly the
    /// database this process is bound to and no other (ADR 0009).
    /// </remarks>
    private const string ListTablesSql = """
        SELECT TABLE_NAME, TABLE_TYPE, TABLE_COMMENT
        FROM INFORMATION_SCHEMA.TABLES
        WHERE TABLE_SCHEMA = DATABASE()
        ORDER BY TABLE_NAME
        """;

    /// <summary>
    /// Lists the schemas the connection's account can see.
    /// </summary>
    private const string ListDatabasesSql = """
        SELECT SCHEMA_NAME
        FROM INFORMATION_SCHEMA.SCHEMATA
        ORDER BY SCHEMA_NAME
        """;

    /// <summary>
    /// Finds the object a name refers to, and which kind it is, or nothing when there is none.
    /// </summary>
    /// <remarks>
    /// Unlike SQLite, MariaDB answers this from the same catalog the columns come from, and a name
    /// that does not exist simply matches no row. The object's comment travels with it, because the
    /// server keeps one where SQLite keeps none.
    /// </remarks>
    private const string DescribeExistsSql = """
        SELECT TABLE_NAME, TABLE_TYPE, TABLE_COMMENT
        FROM INFORMATION_SCHEMA.TABLES
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table
        """;

    /// <summary>
    /// Reads one row per column, in declaration order.
    /// </summary>
    /// <remarks>
    /// <c>COLUMN_TYPE</c> carries the full declaration — <c>bigint(20) unsigned</c> — which is what
    /// the Schema model wants; the base type in <c>DATA_TYPE</c> would throw the width and
    /// signedness away. <c>IS_NULLABLE</c> is the string <c>YES</c>/<c>NO</c> rather than a boolean,
    /// and <c>EXTRA</c> is where the server reports <c>auto_increment</c> among other flags.
    /// </remarks>
    private const string DescribeColumnsSql = """
        SELECT COLUMN_NAME, ORDINAL_POSITION, COLUMN_TYPE, IS_NULLABLE, COLUMN_DEFAULT, EXTRA, COLUMN_COMMENT
        FROM INFORMATION_SCHEMA.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table
        ORDER BY ORDINAL_POSITION
        """;

    /// <summary>
    /// Reads the primary key's columns in key order.
    /// </summary>
    /// <remarks>
    /// MariaDB always names the primary key's constraint <c>PRIMARY</c>.
    /// </remarks>
    private const string DescribePrimaryKeySql = """
        SELECT COLUMN_NAME
        FROM INFORMATION_SCHEMA.KEY_COLUMN_USAGE
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND CONSTRAINT_NAME = 'PRIMARY'
        ORDER BY ORDINAL_POSITION
        """;

    /// <summary>
    /// Reads one row per column of every foreign key, grouped by the constraint's name.
    /// </summary>
    /// <remarks>
    /// <c>KEY_COLUMN_USAGE</c> carries the columns and <c>REFERENTIAL_CONSTRAINTS</c> carries the
    /// actions, so the two are joined on the constraint's name and schema. Rows with no referenced
    /// table are key and index rows, not foreign keys, and are excluded.
    /// </remarks>
    private const string DescribeForeignKeysSql = """
        SELECT kcu.CONSTRAINT_NAME, kcu.COLUMN_NAME, kcu.REFERENCED_TABLE_NAME,
               kcu.REFERENCED_COLUMN_NAME, rc.UPDATE_RULE, rc.DELETE_RULE
        FROM INFORMATION_SCHEMA.KEY_COLUMN_USAGE kcu
        JOIN INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS rc
          ON kcu.CONSTRAINT_NAME = rc.CONSTRAINT_NAME
         AND kcu.TABLE_SCHEMA = rc.CONSTRAINT_SCHEMA
        WHERE kcu.TABLE_SCHEMA = DATABASE() AND kcu.TABLE_NAME = @table
          AND kcu.REFERENCED_TABLE_NAME IS NOT NULL
        ORDER BY kcu.CONSTRAINT_NAME, kcu.ORDINAL_POSITION
        """;

    /// <summary>
    /// Reads one row per column of every index except the primary key's.
    /// </summary>
    /// <remarks>
    /// MariaDB names the primary key's index <c>PRIMARY</c>, and it is excluded because the Schema
    /// model reports the primary key as its own member. <c>NON_UNIQUE</c> is <c>0</c> for a unique
    /// index rather than a boolean.
    /// </remarks>
    private const string DescribeIndexesSql = """
        SELECT INDEX_NAME, NON_UNIQUE, COLUMN_NAME
        FROM INFORMATION_SCHEMA.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND INDEX_NAME <> 'PRIMARY'
        ORDER BY INDEX_NAME, SEQ_IN_INDEX
        """;

    /// <summary>
    /// The MariaDB facts the shared introspection module runs on.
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
        BindLookupParameter = BindTableParameter,
        BindHandleParameter = BindTableParameter,
        MapTable = static reader =>
        {
            var type = TableTypeOf(reader.GetString(1));
            return new TableInfo(
                Name: reader.GetString(0),
                Type: type,
                Comment: IntrospectionText.ReadString(reader, 2));
        },
        MapDatabase = static reader => reader.GetString(0),
        MapObject = static reader =>
        {
            var name = reader.GetString(0);
            return new IntrospectionTarget<string>(
                Handle: name,
                Name: name,
                Type: TableTypeOf(reader.GetString(1)),
                Comment: IntrospectionText.ReadString(reader, 2));
        },
        MapColumn = static (reader, _) => new ColumnInfo(
            Name: reader.GetString(0),
            Ordinal: reader.GetInt32(1),
            DataType: reader.GetString(2),
            IsNullable: reader.GetString(3).Equals("YES", StringComparison.OrdinalIgnoreCase),
            DefaultValue: DefaultValueOf(IntrospectionText.ReadString(reader, 4)),
            IsAutoIncrement: IsAutoIncrement(reader.GetString(5)),
            Comment: IntrospectionText.ReadString(reader, 6)),
        MapPrimaryKeyColumn = static reader => reader.GetString(0),
        MapForeignKeyRow = static (reader, _) => new ForeignKeyRow(
            Name: reader.GetString(0),
            LocalColumn: reader.GetString(1),
            ReferencedTable: reader.GetString(2),
            ReferencedColumn: reader.GetString(3),
            OnDeleteCode: reader.GetString(5),
            OnUpdateCode: reader.GetString(4)),
        MapIndexRow = static (reader, _) => new IndexRow(
            Name: reader.GetString(0),
            IsUnique: reader.GetInt32(1) == 0,
            Column: IntrospectionText.ReadString(reader, 2)),
        FoldName = NameFolding.Preserve,
        NormalizeObjectComment = static (comment, type) =>
            IntrospectionText.ObjectComment(comment, type, ignoredViewComment: "VIEW"),
        NormalizeColumnComment = IntrospectionText.Comment,
        DeleteActions = ReferentialActionCodeTable.Standard,
        UpdateActions = ReferentialActionCodeTable.Standard,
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
    /// Reads whether a column's value is generated on insert.
    /// </summary>
    /// <param name="extra">The column's <c>EXTRA</c> text, a space-separated flag list.</param>
    /// <returns><see langword="true"/> when the column is auto-increment.</returns>
    /// <remarks>
    /// <c>EXTRA</c> holds several flags at once — <c>auto_increment</c>, <c>on update
    /// CURRENT_TIMESTAMP</c>, the generated-column markers — so the flag is looked for as a whole
    /// token rather than as a substring that a longer flag could also contain.
    /// </remarks>
    private static bool IsAutoIncrement(string extra) =>
        extra.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains("auto_increment", StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reads a default value, treating MariaDB's literal <c>NULL</c> text as absent.
    /// </summary>
    /// <param name="reported">The <c>COLUMN_DEFAULT</c> text the catalog reported.</param>
    /// <returns>
    /// The default value, or <see langword="null"/> when the column has none.
    /// </returns>
    /// <remarks>
    /// MariaDB reports the literal text <c>NULL</c> for a nullable column with no explicit default,
    /// whereas MySQL reports SQL NULL. The two mean the same thing — no default — and the Schema
    /// model represents it as C# null.
    /// </remarks>
    private static string? DefaultValueOf(string? reported) =>
        string.Equals(reported, "NULL", StringComparison.OrdinalIgnoreCase)
            ? null
            : reported;

    /// <summary>
    /// Binds a table or view name to the parameter every describe statement names it by.
    /// </summary>
    /// <param name="command">The command to bind to.</param>
    /// <param name="tableName">The name to bind.</param>
    private static void BindTableParameter(DbCommand command, string tableName)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@table";
        parameter.Value = tableName;
        command.Parameters.Add(parameter);
    }
}
