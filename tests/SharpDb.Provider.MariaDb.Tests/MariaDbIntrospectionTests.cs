using System.Data;
using System.Data.Common;
using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.MariaDb.Tests;

/// <summary>
/// MariaDB's own introspection facts, exercised without a database: the SQL-to-model mappings and
/// rules it hands to the shared introspection module.
/// </summary>
/// <remarks>
/// The real catalog behavior stays with the contract and specific suites. These tests pin the
/// MariaDB facts so routing them through the shared module cannot turn them into MySQL's or the
/// shared defaults without a failure.
/// </remarks>
public sealed class MariaDbIntrospectionTests
{
    /// <summary>
    /// Column rows map MariaDB's catalog text, with its literal <c>NULL</c> default read as absent.
    /// </summary>
    [Fact]
    public void Column_mapping_reads_MariaDB_facts_and_treats_the_literal_NULL_default_as_absent()
    {
        using var reader = TableReader(
            [
                ("COLUMN_NAME", typeof(string)),
                ("ORDINAL_POSITION", typeof(int)),
                ("COLUMN_TYPE", typeof(string)),
                ("IS_NULLABLE", typeof(string)),
                ("COLUMN_DEFAULT", typeof(string)),
                ("EXTRA", typeof(string)),
                ("COLUMN_COMMENT", typeof(string)),
            ],
            ["id", 1, "int(11)", "NO", null, "auto_increment", null],
            ["body", 2, "text", "YES", "NULL", "", null],
            ["stamp", 3, "timestamp", "NO", "current_timestamp()", "on update CURRENT_TIMESTAMP", "the stamp column"]);
        var target = new IntrospectionTarget<string>("annotated", "annotated", TableType.Table, null);

        Assert.True(reader.Read());
        var id = MariaDbIntrospection.Facts.MapColumn(reader, target);
        Assert.Equal("id", id.Name);
        Assert.Equal(1, id.Ordinal);
        Assert.Equal("int(11)", id.DataType);
        Assert.False(id.IsNullable);
        Assert.Null(id.DefaultValue);
        Assert.True(id.IsAutoIncrement);
        Assert.Null(id.Comment);

        Assert.True(reader.Read());
        var body = MariaDbIntrospection.Facts.MapColumn(reader, target);
        Assert.True(body.IsNullable);
        Assert.Null(body.DefaultValue);
        Assert.False(body.IsAutoIncrement);

        Assert.True(reader.Read());
        var stamp = MariaDbIntrospection.Facts.MapColumn(reader, target);
        Assert.Equal("current_timestamp()", stamp.DefaultValue);
        Assert.False(stamp.IsAutoIncrement);
        Assert.Equal("the stamp column", stamp.Comment);
    }

    /// <summary>
    /// Foreign-key row ordinals keep MariaDB's update and delete rules apart, and a zero
    /// <c>NON_UNIQUE</c> reads as a unique index.
    /// </summary>
    [Fact]
    public void Foreign_key_and_index_rows_carry_MariaDBs_action_and_uniqueness_facts()
    {
        using var foreignKeyReader = TableReader(
            [
                ("CONSTRAINT_NAME", typeof(string)),
                ("COLUMN_NAME", typeof(string)),
                ("REFERENCED_TABLE_NAME", typeof(string)),
                ("REFERENCED_COLUMN_NAME", typeof(string)),
                ("UPDATE_RULE", typeof(string)),
                ("DELETE_RULE", typeof(string)),
            ],
            ["fk_child_parent", "parent_id", "parent", "id", "CASCADE", "SET NULL"]);
        var target = new IntrospectionTarget<string>("child", "child", TableType.Table, null);

        Assert.True(foreignKeyReader.Read());
        var foreignKey = MariaDbIntrospection.Facts.MapForeignKeyRow(foreignKeyReader, target);
        Assert.Equal("fk_child_parent", foreignKey.Name);
        Assert.Equal("parent_id", foreignKey.LocalColumn);
        Assert.Equal("parent", foreignKey.ReferencedTable);
        Assert.Equal("id", foreignKey.ReferencedColumn);
        Assert.Equal("CASCADE", foreignKey.OnUpdateCode);
        Assert.Equal("SET NULL", foreignKey.OnDeleteCode);

        using var indexReader = TableReader(
            [
                ("INDEX_NAME", typeof(string)),
                ("NON_UNIQUE", typeof(int)),
                ("COLUMN_NAME", typeof(string)),
            ],
            ["idx_unique", 0, "email"],
            ["idx_expression", 1, null]);

        Assert.True(indexReader.Read());
        var unique = MariaDbIntrospection.Facts.MapIndexRow(indexReader, target);
        Assert.Equal("idx_unique", unique.Name);
        Assert.True(unique.IsUnique);
        Assert.Equal("email", unique.Column);

        Assert.True(indexReader.Read());
        var expression = MariaDbIntrospection.Facts.MapIndexRow(indexReader, target);
        Assert.False(expression.IsUnique);
        Assert.Null(expression.Column);
    }

    /// <summary>
    /// Object comments suppress MariaDB's <c>VIEW</c> placeholder on views, and column comments
    /// treat whitespace as absent.
    /// </summary>
    [Fact]
    public void Comment_rules_match_MariaDBs_catalog_text()
    {
        Assert.Null(MariaDbIntrospection.Facts.NormalizeObjectComment("VIEW", TableType.View));
        Assert.Null(MariaDbIntrospection.Facts.NormalizeObjectComment(" view ", TableType.View));
        Assert.Null(MariaDbIntrospection.Facts.NormalizeObjectComment("   ", TableType.Table));
        Assert.Null(MariaDbIntrospection.Facts.NormalizeObjectComment(null, TableType.Table));
        Assert.Equal("VIEW", MariaDbIntrospection.Facts.NormalizeObjectComment("VIEW", TableType.Table));
        Assert.Equal(
            "a table comment",
            MariaDbIntrospection.Facts.NormalizeObjectComment("a table comment", TableType.Table));

        Assert.Null(MariaDbIntrospection.Facts.NormalizeColumnComment("   "));
        Assert.Equal(
            "the title column",
            MariaDbIntrospection.Facts.NormalizeColumnComment("the title column"));
    }

    /// <summary>
    /// MariaDB keeps <c>RESTRICT</c> and <c>NO ACTION</c> apart, and each decodes to its own value.
    /// </summary>
    [Fact]
    public void Standard_actions_keep_RESTRICT_and_NO_ACTION_apart()
    {
        Assert.Equal(ForeignKeyAction.Restrict, MariaDbIntrospection.Facts.DeleteActions.Decode("RESTRICT"));
        Assert.Equal(ForeignKeyAction.NoAction, MariaDbIntrospection.Facts.UpdateActions!.Decode("NO ACTION"));

        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => MariaDbIntrospection.Facts.DeleteActions.Decode("BOGUS"));
        Assert.Equal("action", exception.ParamName);
        Assert.Equal("BOGUS", exception.ActualValue);
        Assert.Contains("Unknown referential action.", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Builds a forward-only reader over one table of in-memory rows.
    /// </summary>
    /// <param name="columns">The column names and CLR types, in ordinal order.</param>
    /// <param name="rows">The row values; <see langword="null"/> stands for the database's NULL.</param>
    /// <returns>The reader, owned by the caller.</returns>
    private static DbDataReader TableReader(
        (string Name, Type Type)[] columns,
        params object?[][] rows)
    {
        var table = new DataTable();
        foreach (var (name, type) in columns)
        {
            table.Columns.Add(name, type);
        }

        foreach (var row in rows)
        {
            table.Rows.Add(row);
        }

        return table.CreateDataReader();
    }
}
