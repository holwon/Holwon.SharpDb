using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Introspection;
using SharpDb.Provider.Shared.Tests.Fakes;

namespace SharpDb.Provider.Shared.Tests.Introspection;

/// <summary>
/// The shared introspection orchestration: table and database listings, object lookup, the four
/// child reads, grouping and Schema model assembly.
/// </summary>
public sealed class SchemaIntrospectionTests
{
    /// <summary>
    /// A found table's column rows become the Schema model's columns, with comments normalised.
    /// </summary>
    [Fact]
    public async Task DescribeTable_maps_column_rows_into_the_schema_model()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["catalog_handle", "users", "TABLE", "a table comment"]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"],
            ["id", 1, "int", false, null, true, null],
            ["name", 2, "varchar(50)", true, "'none'", false, "   "],
            ["email", 3, "varchar(255)", true, null, false, "Full name"]));
        connection.Readers.Enqueue(Reader(["name"], ["id"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"]));
        connection.Readers.Enqueue(Reader(["name", "unique", "column"]));

        var introspection = new SchemaIntrospection<string>(TestIntrospection.Default);

        var schema = await introspection.DescribeTableAsync(connection, "requested", CancellationToken.None);

        Assert.NotNull(schema);
        Assert.Equal("users", schema.Name);
        Assert.Equal(TableType.Table, schema.Type);
        Assert.Equal("a table comment", schema.Comment);
        Assert.Equal(["id"], schema.PrimaryKey);
        Assert.Empty(schema.ForeignKeys);
        Assert.Empty(schema.Indexes);
        Assert.Collection(
            schema.Columns,
            column =>
            {
                Assert.Equal("id", column.Name);
                Assert.Equal(1, column.Ordinal);
                Assert.Equal("int", column.DataType);
                Assert.False(column.IsNullable);
                Assert.Null(column.DefaultValue);
                Assert.True(column.IsAutoIncrement);
                Assert.Null(column.Comment);
            },
            column =>
            {
                Assert.Equal("name", column.Name);
                Assert.Equal(2, column.Ordinal);
                Assert.Equal("varchar(50)", column.DataType);
                Assert.True(column.IsNullable);
                Assert.Equal("'none'", column.DefaultValue);
                Assert.False(column.IsAutoIncrement);
                Assert.Null(column.Comment);
            },
            column =>
            {
                Assert.Equal("email", column.Name);
                Assert.Null(column.DefaultValue);
                Assert.Equal("Full name", column.Comment);
            });
    }

    /// <summary>
    /// A missing object returns null after the lookup alone; no child statement runs.
    /// </summary>
    [Fact]
    public async Task DescribeTable_returns_null_without_reading_children_when_object_is_missing()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(["handle", "name", "kind", "comment"]));
        var introspection = new SchemaIntrospection<string>(TestIntrospection.Default);

        var schema = await introspection.DescribeTableAsync(connection, "missing", CancellationToken.None);

        Assert.Null(schema);
        var command = Assert.Single(connection.ExecutedCommands);
        Assert.Equal(TestIntrospection.FindObjectSql, command.CommandText);
        var parameter = Assert.Single(command.Parameters.Cast<FakeDbParameter>());
        Assert.Equal("@lookup", parameter.ParameterName);
        Assert.Equal("missing", parameter.Value);
    }

    /// <summary>
    /// Child reads bind the lookup's catalog handle, while the lookup itself binds the caller's name.
    /// </summary>
    [Fact]
    public async Task DescribeTable_binds_lookup_with_requested_name_and_children_with_handle()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["catalog_handle", "reported_name", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"]));
        connection.Readers.Enqueue(Reader(["name"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"]));
        connection.Readers.Enqueue(Reader(["name", "unique", "column"]));
        var introspection = new SchemaIntrospection<string>(TestIntrospection.Default);

        await introspection.DescribeTableAsync(connection, "requested_name", CancellationToken.None);

        Assert.Equal(5, connection.ExecutedCommands.Count);
        Assert.Equal(TestIntrospection.FindObjectSql, connection.ExecutedCommands[0].CommandText);
        Assert.Equal(
            ["@lookup:requested_name"],
            BindingDescriptions(connection.ExecutedCommands[0]));
        Assert.Equal(TestIntrospection.ReadColumnsSql, connection.ExecutedCommands[1].CommandText);
        Assert.Equal(TestIntrospection.ReadPrimaryKeySql, connection.ExecutedCommands[2].CommandText);
        Assert.Equal(TestIntrospection.ReadForeignKeysSql, connection.ExecutedCommands[3].CommandText);
        Assert.Equal(TestIntrospection.ReadIndexesSql, connection.ExecutedCommands[4].CommandText);
        for (var index = 1; index < connection.ExecutedCommands.Count; index++)
        {
            Assert.Equal(
                ["@handle:catalog_handle"],
                BindingDescriptions(connection.ExecutedCommands[index]));
        }
    }

    /// <summary>
    /// A phase-specific binder overrides the default handle binder for statements that repeat or
    /// reshape the parameter (Db2's two-placeholder index query).
    /// </summary>
    [Fact]
    public async Task DescribeTable_uses_a_phase_specific_binder_for_that_statement()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["orders", "orders", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"]));
        connection.Readers.Enqueue(Reader(["name"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"]));
        connection.Readers.Enqueue(Reader(["name", "unique", "column"]));
        var engine = TestIntrospection.Default with
        {
            BindIndexesParameter = static (command, handle) =>
            {
                AddParameter(command, "@left", handle);
                AddParameter(command, "@right", handle);
            },
        };
        var introspection = new SchemaIntrospection<string>(engine);

        await introspection.DescribeTableAsync(connection, "orders", CancellationToken.None);

        var indexesCommand = connection.ExecutedCommands[4];
        Assert.Equal(["@left:orders", "@right:orders"], BindingDescriptions(indexesCommand));
    }

    /// <summary>
    /// Foreign-key rows are grouped by constraint name, columns stay in row order, absent
    /// referenced columns drop out, and action codes decode through the engine's table.
    /// </summary>
    [Fact]
    public async Task DescribeTable_groups_foreign_keys_and_decodes_their_actions()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["orders", "orders", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"]));
        connection.Readers.Enqueue(Reader(["name"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"],
            ["fk_orders_org", "org_id", "orgs", "id", "CASCADE", "NO ACTION"],
            ["fk_orders_org", "tenant_id", "orgs", "tenant_id", "CASCADE", "NO ACTION"],
            ["fk_orders_node", "node_id", "nodes", null, "SET NULL", "SET DEFAULT"]));
        connection.Readers.Enqueue(Reader(["name", "unique", "column"]));
        var introspection = new SchemaIntrospection<string>(TestIntrospection.Default);

        var schema = await introspection.DescribeTableAsync(connection, "orders", CancellationToken.None);

        Assert.NotNull(schema);
        Assert.Collection(
            schema.ForeignKeys,
            foreignKey =>
            {
                Assert.Equal("fk_orders_org", foreignKey.Name);
                Assert.Equal(["org_id", "tenant_id"], foreignKey.Columns);
                Assert.Equal("orgs", foreignKey.ReferencedTable);
                Assert.Equal(["id", "tenant_id"], foreignKey.ReferencedColumns);
                Assert.Equal(ForeignKeyAction.Cascade, foreignKey.OnDelete);
                Assert.Equal(ForeignKeyAction.NoAction, foreignKey.OnUpdate);
            },
            foreignKey =>
            {
                Assert.Equal("fk_orders_node", foreignKey.Name);
                Assert.Equal(["node_id"], foreignKey.Columns);
                Assert.Equal("nodes", foreignKey.ReferencedTable);
                Assert.Empty(foreignKey.ReferencedColumns);
                Assert.Equal(ForeignKeyAction.SetNull, foreignKey.OnDelete);
                Assert.Equal(ForeignKeyAction.SetDefault, foreignKey.OnUpdate);
            });
    }

    /// <summary>
    /// An unknown foreign-key action fails loudly instead of being folded into NoAction.
    /// </summary>
    [Fact]
    public async Task DescribeTable_throws_when_a_foreign_key_action_code_is_unknown()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["orders", "orders", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"]));
        connection.Readers.Enqueue(Reader(["name"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"],
            ["fk_orders_org", "org_id", "orgs", "id", "BOGUS", "NO ACTION"]));
        var introspection = new SchemaIntrospection<string>(TestIntrospection.Default);

        var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => introspection.DescribeTableAsync(connection, "orders", CancellationToken.None));

        Assert.Equal("action", exception.ParamName);
        Assert.Equal("BOGUS", exception.ActualValue);
    }

    /// <summary>
    /// An engine with no update rule reports NoAction for every foreign key's OnUpdate.
    /// </summary>
    [Fact]
    public async Task DescribeTable_reports_no_action_for_update_when_the_engine_has_no_update_rule()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["orders", "orders", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"]));
        connection.Readers.Enqueue(Reader(["name"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"],
            ["fk_orders_org", "org_id", "orgs", "id", "CASCADE", "IGNORED"]));
        connection.Readers.Enqueue(Reader(["name", "unique", "column"]));
        var introspection = new SchemaIntrospection<string>(
            TestIntrospection.Default with { UpdateActions = null });

        var schema = await introspection.DescribeTableAsync(connection, "orders", CancellationToken.None);

        Assert.NotNull(schema);
        var foreignKey = Assert.Single(schema.ForeignKeys);
        Assert.Equal(ForeignKeyAction.Cascade, foreignKey.OnDelete);
        Assert.Equal(ForeignKeyAction.NoAction, foreignKey.OnUpdate);
    }

    /// <summary>
    /// Index rows are grouped by index name, expression columns are left out, and index order follows
    /// first appearance.
    /// </summary>
    [Fact]
    public async Task DescribeTable_groups_indexes_and_skips_expression_columns()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["orders", "orders", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"]));
        connection.Readers.Enqueue(Reader(["name"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"]));
        connection.Readers.Enqueue(Reader(
            ["name", "unique", "column"],
            ["idx_orders_a", true, "a"],
            ["idx_orders_a", true, null],
            ["idx_orders_a", true, "b"],
            ["idx_orders_b", false, "c"]));
        var introspection = new SchemaIntrospection<string>(TestIntrospection.Default);

        var schema = await introspection.DescribeTableAsync(connection, "orders", CancellationToken.None);

        Assert.NotNull(schema);
        Assert.Collection(
            schema.Indexes,
            index =>
            {
                Assert.Equal("idx_orders_a", index.Name);
                Assert.True(index.IsUnique);
                Assert.Equal(["a", "b"], index.Columns);
            },
            index =>
            {
                Assert.Equal("idx_orders_b", index.Name);
                Assert.False(index.IsUnique);
                Assert.Equal(["c"], index.Columns);
            });
    }

    /// <summary>
    /// Foreign-key and index rows are grouped by their reported names, so two catalog spellings
    /// that fold to one name are one foreign key or one index in the Schema model.
    /// </summary>
    [Fact]
    public async Task DescribeTable_groups_foreign_keys_and_indexes_after_name_folding()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["ORDERS", "ORDERS", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"]));
        connection.Readers.Enqueue(Reader(["name"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"],
            ["FK_ORDERS_ORG", "ORG_ID", "ORGS", "ID", "CASCADE", "NO ACTION"],
            ["fk_orders_org", "TENANT_ID", "ORGS", "TENANT_ID", "CASCADE", "NO ACTION"]));
        connection.Readers.Enqueue(Reader(
            ["name", "unique", "column"],
            ["IDX_ORDERS_A", true, "COL_A"],
            ["idx_orders_a", true, "COL_B"]));
        var introspection = new SchemaIntrospection<string>(TestIntrospection.Default with
        {
            FoldName = NameFolding.FoldUppercaseUnquoted,
        });

        var schema = await introspection.DescribeTableAsync(connection, "orders", CancellationToken.None);

        Assert.NotNull(schema);
        var foreignKey = Assert.Single(schema.ForeignKeys);
        Assert.Equal("fk_orders_org", foreignKey.Name);
        Assert.Equal(["org_id", "tenant_id"], foreignKey.Columns);
        Assert.Equal("orgs", foreignKey.ReferencedTable);
        Assert.Equal(["id", "tenant_id"], foreignKey.ReferencedColumns);
        Assert.Equal(ForeignKeyAction.Cascade, foreignKey.OnDelete);
        var index = Assert.Single(schema.Indexes);
        Assert.Equal("idx_orders_a", index.Name);
        Assert.True(index.IsUnique);
        Assert.Equal(["col_a", "col_b"], index.Columns);
    }

    /// <summary>
    /// The table listing loop maps every row, applies name folding and comment normalisation, then
    /// lets the engine reorder the result.
    /// </summary>
    [Fact]
    public async Task ListTables_maps_rows_and_applies_name_folding_comment_rules_and_ordering()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["name", "kind", "comment"],
            ["USERS", "TABLE", null],
            ["ORDERS", "TABLE", "a comment"],
            ["orders_view", "VIEW", "VIEW"]));
        var engine = TestIntrospection.Default with
        {
            FoldName = NameFolding.FoldUppercaseUnquoted,
            TransformTables = static rows => rows
                .OrderBy(table => table.Name, StringComparer.Ordinal)
                .ToArray(),
        };
        var introspection = new SchemaIntrospection<string>(engine);

        var tables = await introspection.ListTablesAsync(connection, CancellationToken.None);

        Assert.Collection(
            tables,
            table =>
            {
                Assert.Equal("orders", table.Name);
                Assert.Equal(TableType.Table, table.Type);
                Assert.Equal("a comment", table.Comment);
            },
            table =>
            {
                Assert.Equal("orders_view", table.Name);
                Assert.Equal(TableType.View, table.Type);
                Assert.Null(table.Comment);
            },
            table =>
            {
                Assert.Equal("users", table.Name);
                Assert.Equal(TableType.Table, table.Type);
                Assert.Null(table.Comment);
            });
    }

    /// <summary>
    /// The database listing loop maps every row, applies name folding before the engine's dedup and
    /// ordering hook, and returns the transformed names.
    /// </summary>
    [Fact]
    public async Task ListDatabases_maps_rows_and_applies_name_folding_and_transformation()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["name"],
            ["APP"],
            ["MixedCase"],
            ["APP"]));
        var engine = TestIntrospection.Default with
        {
            FoldName = NameFolding.FoldUppercaseUnquoted,
            TransformDatabases = static rows => rows
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray(),
        };
        var introspection = new SchemaIntrospection<string>(engine);

        var databases = await introspection.ListDatabasesAsync(connection, CancellationToken.None);

        Assert.Equal(["MixedCase", "app"], databases);
        Assert.Equal(TestIntrospection.ListDatabasesSql, Assert.Single(connection.ExecutedCommands).CommandText);
    }

    /// <summary>
    /// An engine's column adjustment runs after the primary key is known, so derived facts such as
    /// SQLite's auto-increment can be computed from both.
    /// </summary>
    [Fact]
    public async Task DescribeTable_applies_engine_column_adjustment_after_primary_key_is_known()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["items", "items", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"],
            ["id", 1, "INTEGER", false, null, false, null],
            ["label", 2, "TEXT", true, null, false, null]));
        connection.Readers.Enqueue(Reader(["name"], ["id"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"]));
        connection.Readers.Enqueue(Reader(["name", "unique", "column"]));
        var engine = TestIntrospection.Default with
        {
            AdjustColumns = static (columns, primaryKey) => columns
                .Select(column => column with
                {
                    IsAutoIncrement = primaryKey.Count == 1
                        && column.Name == primaryKey[0]
                        && column.DataType.Equals("INTEGER", StringComparison.OrdinalIgnoreCase),
                })
                .ToArray(),
        };
        var introspection = new SchemaIntrospection<string>(engine);

        var schema = await introspection.DescribeTableAsync(connection, "items", CancellationToken.None);

        Assert.NotNull(schema);
        Assert.True(schema.Columns.Single(column => column.Name == "id").IsAutoIncrement);
        Assert.False(schema.Columns.Single(column => column.Name == "label").IsAutoIncrement);
    }

    /// <summary>
    /// An engine whose one statement supplies both columns and primary key supplies a custom reader,
    /// which replaces the standard two reads and still gets name folding, comment normalisation and
    /// column adjustment.
    /// </summary>
    [Fact]
    public async Task DescribeTable_uses_a_custom_columns_and_primary_key_reader_when_the_engine_supplies_one()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["items", "items", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"]));
        connection.Readers.Enqueue(Reader(["name", "unique", "column"]));
        string? seenHandle = null;
        var engine = TestIntrospection.Default with
        {
            FoldName = NameFolding.FoldUppercaseUnquoted,
            ReadColumnsAndPrimaryKeyCustom = (_, handle, _) =>
            {
                seenHandle = handle;
                return Task.FromResult(new ColumnsAndPrimaryKey(
                    [
                        new ColumnInfo("ID", 1, "INTEGER", IsNullable: false, null, false, "   "),
                        new ColumnInfo("LABEL", 2, "TEXT", IsNullable: true, null, false, "Shown"),
                    ],
                    ["ID"]));
            },
            AdjustColumns = static (columns, primaryKey) => columns
                .Select(column => column with
                {
                    IsAutoIncrement = primaryKey.Count == 1
                        && column.Name == primaryKey[0]
                        && column.DataType.Equals("INTEGER", StringComparison.OrdinalIgnoreCase),
                })
                .ToArray(),
        };
        var introspection = new SchemaIntrospection<string>(engine);

        var schema = await introspection.DescribeTableAsync(connection, "items", CancellationToken.None);

        Assert.NotNull(schema);
        Assert.Equal("items", seenHandle);
        Assert.Equal(["id"], schema.PrimaryKey);
        Assert.Collection(
            schema.Columns,
            column =>
            {
                Assert.Equal("id", column.Name);
                Assert.Null(column.Comment);
                Assert.True(column.IsAutoIncrement);
            },
            column =>
            {
                Assert.Equal("label", column.Name);
                Assert.Equal("Shown", column.Comment);
                Assert.False(column.IsAutoIncrement);
            });
        Assert.Equal(3, connection.ExecutedCommands.Count);
        Assert.Equal(TestIntrospection.FindObjectSql, connection.ExecutedCommands[0].CommandText);
        Assert.Equal(TestIntrospection.ReadForeignKeysSql, connection.ExecutedCommands[1].CommandText);
        Assert.Equal(TestIntrospection.ReadIndexesSql, connection.ExecutedCommands[2].CommandText);
        Assert.Equal(["@handle:items"], BindingDescriptions(connection.ExecutedCommands[1]));
    }

    /// <summary>
    /// An engine whose indexes need more than one query supplies a custom reader, which receives the
    /// lookup handle and replaces the standard index statement.
    /// </summary>
    [Fact]
    public async Task DescribeTable_uses_a_custom_index_reader_when_the_engine_supplies_one()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["items", "items", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"]));
        connection.Readers.Enqueue(Reader(["name"]));
        connection.Readers.Enqueue(Reader(
            ["name", "local", "referenced_table", "referenced_column", "on_delete", "on_update"]));
        string? seenHandle = null;
        var engine = TestIntrospection.Default with
        {
            ReadIndexesCustom = (_, handle, _) =>
            {
                seenHandle = handle;
                return Task.FromResult<IReadOnlyList<IndexInfo>>(
                    [new IndexInfo("idx_custom", IsUnique: true, ["label"])]);
            },
        };
        var introspection = new SchemaIntrospection<string>(engine);

        var schema = await introspection.DescribeTableAsync(connection, "items", CancellationToken.None);

        Assert.NotNull(schema);
        Assert.Equal("items", seenHandle);
        var index = Assert.Single(schema.Indexes);
        Assert.Equal("idx_custom", index.Name);
        Assert.True(index.IsUnique);
        Assert.Equal(["label"], index.Columns);
        Assert.Equal(4, connection.ExecutedCommands.Count);
    }

    /// <summary>
    /// Every statement is built through the engine's command factory, so an engine can apply
    /// command-level settings such as Oracle's bind-by-name and LONG fetch size.
    /// </summary>
    [Fact]
    public async Task DescribeTable_creates_commands_through_the_engine_factory()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(["name"], ["app"]));
        var engine = TestIntrospection.Default with
        {
            CreateCommand = static connection =>
            {
                var command = connection.CreateCommand();
                command.CommandTimeout = 17;
                return command;
            },
        };
        var introspection = new SchemaIntrospection<string>(engine);

        await introspection.ListDatabasesAsync(connection, CancellationToken.None);

        Assert.Equal(17, Assert.Single(connection.ExecutedCommands).CommandTimeout);
    }

    /// <summary>
    /// An engine that supplies neither a primary-key statement nor a combined columns-and-primary-key
    /// reader fails with a clear error instead of running an empty statement.
    /// </summary>
    [Fact]
    public async Task DescribeTable_rejects_an_engine_with_no_primary_key_statement_or_combined_reader()
    {
        var connection = new FakeDbConnection();
        connection.Readers.Enqueue(Reader(
            ["handle", "name", "kind", "comment"],
            ["items", "items", "TABLE", null]));
        connection.Readers.Enqueue(Reader(
            ["name", "ordinal", "type", "nullable", "default", "auto", "comment"]));
        var engine = TestIntrospection.Default with
        {
            Sql = TestIntrospection.Default.Sql with { ReadPrimaryKey = null },
        };
        var introspection = new SchemaIntrospection<string>(engine);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => introspection.DescribeTableAsync(connection, "items", CancellationToken.None));

        Assert.Contains("primary-key", exception.Message, StringComparison.Ordinal);
    }

    private static string[] BindingDescriptions(FakeDbCommand command) =>
        command.Parameters
            .Cast<FakeDbParameter>()
            .Select(parameter => $"{parameter.ParameterName}:{parameter.Value}")
            .ToArray();

    private static void AddParameter(System.Data.Common.DbCommand command, string name, string value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static FakeDbDataReader Reader(string[] columns, params object?[][] rows) =>
        new(columns, rows);
}
