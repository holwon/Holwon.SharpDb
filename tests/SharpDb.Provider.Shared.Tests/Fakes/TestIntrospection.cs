using System.Data.Common;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.Shared.Tests.Fakes;

/// <summary>
/// The default test engine facts: simple column layouts and standard rules, so a test can override
/// just the fact it is exercising.
/// </summary>
internal static class TestIntrospection
{
    internal const string ListTablesSql = "test:list-tables";
    internal const string ListDatabasesSql = "test:list-databases";
    internal const string FindObjectSql = "test:find-object";
    internal const string ReadColumnsSql = "test:read-columns";
    internal const string ReadPrimaryKeySql = "test:read-primary-key";
    internal const string ReadForeignKeysSql = "test:read-foreign-keys";
    internal const string ReadIndexesSql = "test:read-indexes";

    internal static EngineIntrospection<string> Default { get; } = new()
    {
        Sql = new IntrospectionSql(
            ListTables: ListTablesSql,
            ListDatabases: ListDatabasesSql,
            FindObject: FindObjectSql,
            ReadColumns: ReadColumnsSql,
            ReadPrimaryKey: ReadPrimaryKeySql,
            ReadForeignKeys: ReadForeignKeysSql,
            ReadIndexes: ReadIndexesSql),
        BindLookupParameter = static (command, tableName) =>
            AddParameter(command, "@lookup", tableName),
        BindHandleParameter = static (command, handle) =>
            AddParameter(command, "@handle", handle),
        MapTable = static reader => new TableInfo(
            Name: reader.GetString(0),
            Type: TableTypeOf(reader.GetString(1)),
            Comment: IntrospectionText.ReadString(reader, 2)),
        MapDatabase = static reader => reader.GetString(0),
        MapObject = static reader => new IntrospectionTarget<string>(
            Handle: reader.GetString(0),
            Name: reader.GetString(1),
            Type: TableTypeOf(reader.GetString(2)),
            Comment: IntrospectionText.ReadString(reader, 3)),
        MapColumn = static (reader, _) => new ColumnInfo(
            Name: reader.GetString(0),
            Ordinal: reader.GetInt32(1),
            DataType: reader.GetString(2),
            IsNullable: reader.GetBoolean(3),
            DefaultValue: IntrospectionText.ReadString(reader, 4),
            IsAutoIncrement: reader.GetBoolean(5),
            Comment: IntrospectionText.ReadString(reader, 6)),
        MapPrimaryKeyColumn = static reader => reader.GetString(0),
        MapForeignKeyRow = static (reader, _) => new ForeignKeyRow(
            Name: reader.GetString(0),
            LocalColumn: reader.GetString(1),
            ReferencedTable: reader.GetString(2),
            ReferencedColumn: IntrospectionText.ReadString(reader, 3),
            OnDeleteCode: reader.GetString(4),
            OnUpdateCode: reader.GetString(5)),
        MapIndexRow = static (reader, _) => new IndexRow(
            Name: reader.GetString(0),
            IsUnique: reader.GetBoolean(1),
            Column: IntrospectionText.ReadString(reader, 2)),
        NormalizeObjectComment = static (comment, type) =>
            IntrospectionText.ObjectComment(comment, type, "VIEW"),
        NormalizeColumnComment = IntrospectionText.Comment,
        DeleteActions = ReferentialActionCodeTable.Standard,
        UpdateActions = ReferentialActionCodeTable.Standard,
    };

    private static TableType TableTypeOf(string reported) =>
        reported.Equals("VIEW", StringComparison.OrdinalIgnoreCase)
            ? TableType.View
            : TableType.Table;

    private static void AddParameter(DbCommand command, string name, string value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
