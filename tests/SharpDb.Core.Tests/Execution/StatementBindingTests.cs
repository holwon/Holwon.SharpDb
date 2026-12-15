using SharpDb.Abstractions;
using SharpDb.Core.Execution;

namespace SharpDb.Core.Tests.Execution;

/// <summary>
/// The statement binding, observed through its answer: given a statement, the caller's values and
/// the dialect an engine declares, whether every placeholder is bound, what statement the Driver
/// is handed, and in what order the values bind.
/// </summary>
/// <remarks>
/// One scan has to answer three questions at once — is any placeholder missing a value, how is each
/// marker spelled for the engine, and which value binds to each position. These assertions pin the
/// answers at the module's interface rather than at any helper behind it: the same scan skips
/// data, prose and quoted identifiers, rewrites only real placeholders, and produces the ordered
/// values Db2's positional Driver needs.
/// </remarks>
public class StatementBindingTests
{
    /// <summary>
    /// A statement without a placeholder comes back unchanged, bound, with no parameters.
    /// </summary>
    [Theory]
    [InlineData(SqlDialect.Generic)]
    [InlineData(SqlDialect.PostgreSql)]
    [InlineData(SqlDialect.Oracle)]
    [InlineData(SqlDialect.MsSql)]
    [InlineData(SqlDialect.Db2)]
    public void A_statement_with_no_placeholder_comes_back_unchanged(SqlDialect dialect)
    {
        const string sql = "SELECT id FROM readings";

        var binding = StatementBinding.Bind(sql, null, dialect);

        Assert.True(binding.IsBound);
        Assert.Same(sql, binding.Sql);
        Assert.Empty(binding.Parameters);
    }

    /// <summary>
    /// A placeholder with no supplied value leaves the statement unbound.
    /// </summary>
    [Theory]
    [InlineData("SELECT id FROM readings WHERE id = @id")]
    [InlineData("SELECT * FROM t WHERE a = @a AND b = @b")]
    [InlineData("SELECT count(*) FROM t WHERE label = @name")]
    public void An_unbound_placeholder_is_found(string sql)
    {
        Assert.False(StatementBinding.Bind(sql, null, SqlDialect.Generic).IsBound);
    }

    /// <summary>
    /// The unbound placeholder is reported by name, without its marker.
    /// </summary>
    [Fact]
    public void The_unbound_placeholder_is_named_without_its_marker()
    {
        var binding = StatementBinding.Bind(
            "SELECT id FROM readings WHERE id = @id",
            null,
            SqlDialect.Generic);

        Assert.Equal("id", binding.UnboundPlaceholder);
    }

    /// <summary>
    /// A supplied value satisfies its placeholder and leaves none unbound.
    /// </summary>
    [Fact]
    public void A_supplied_value_satisfies_its_placeholder()
    {
        var supplied = new Dictionary<string, object?> { ["id"] = 1 };

        var binding = StatementBinding.Bind(
            "SELECT id FROM readings WHERE id = @id",
            supplied,
            SqlDialect.Generic);

        Assert.True(binding.IsBound);
        Assert.Null(binding.UnboundPlaceholder);
    }

    /// <summary>
    /// The first placeholder with no supplied value is the one reported when an earlier one is
    /// supplied.
    /// </summary>
    [Fact]
    public void The_second_placeholder_is_found_when_the_first_is_supplied()
    {
        var supplied = new Dictionary<string, object?> { ["a"] = 1 };

        var binding = StatementBinding.Bind(
            "SELECT * FROM t WHERE a = @a AND b = @b",
            supplied,
            SqlDialect.Generic);

        Assert.Equal("b", binding.UnboundPlaceholder);
    }

    /// <summary>
    /// A value whose name differs only in case still satisfies its placeholder.
    /// </summary>
    [Fact]
    public void A_value_whose_name_differs_in_case_still_satisfies_it()
    {
        // Measured: MySQL matches a placeholder to a value of any case, so a check that did not
        // would refuse a statement the database would have run.
        var supplied = new Dictionary<string, object?> { ["ID"] = 1 };

        var binding = StatementBinding.Bind(
            "SELECT id FROM readings WHERE id = @id",
            supplied,
            SqlDialect.Generic);

        Assert.True(binding.IsBound);
    }

    /// <summary>
    /// An empty parameter object leaves the statement's placeholder unbound.
    /// </summary>
    [Fact]
    public void An_empty_parameter_object_leaves_every_placeholder_unbound()
    {
        var binding = StatementBinding.Bind(
            "SELECT id FROM readings WHERE id = @id",
            new Dictionary<string, object?>(),
            SqlDialect.Generic);

        Assert.Equal("id", binding.UnboundPlaceholder);
    }

    /// <summary>
    /// An at sign inside data, a quoted identifier or a comment is not a placeholder.
    /// </summary>
    [Theory]
    [InlineData("SELECT id FROM readings WHERE note = '@id'")]
    [InlineData("SELECT `@id` FROM t")]
    [InlineData("SELECT \"@id\" FROM t")]
    [InlineData("SELECT id FROM readings -- @commented")]
    [InlineData("SELECT id FROM readings /* @commented */")]
    public void An_at_sign_in_data_a_quoted_identifier_or_a_comment_is_not_a_placeholder(string sql)
    {
        var binding = StatementBinding.Bind(sql, null, SqlDialect.Generic);

        Assert.True(binding.IsBound);
        Assert.Same(sql, binding.Sql);
    }

    /// <summary>
    /// A doubled quote stays inside its string literal, so a later placeholder is still found.
    /// </summary>
    [Fact]
    public void A_placeholder_after_a_string_that_contains_a_quote_is_still_found()
    {
        // The doubled quote is an escaped quote inside the literal, not the end of it, so the
        // scan must not mistake the remainder of the literal for statement text.
        var binding = StatementBinding.Bind(
            "SELECT 'it''s' AS note FROM readings WHERE id = @id",
            null,
            SqlDialect.Generic);

        Assert.Equal("id", binding.UnboundPlaceholder);
    }

    /// <summary>
    /// A placeholder after a quoted identifier is still found.
    /// </summary>
    [Theory]
    [InlineData("SELECT `id` FROM `t` WHERE x = @x")]
    [InlineData("SELECT \"id\" FROM \"t\" WHERE x = @x")]
    public void A_placeholder_after_a_quoted_identifier_is_still_found(string sql)
    {
        var binding = StatementBinding.Bind(sql, null, SqlDialect.Generic);

        Assert.Equal("x", binding.UnboundPlaceholder);
    }

    /// <summary>
    /// An at sign that forms an operator or stands apart from a name is not a placeholder.
    /// </summary>
    [Theory]
    [InlineData("SELECT 1 @@ 2")]
    [InlineData("SELECT a @> b FROM t")]
    [InlineData("SELECT a @- b FROM t")]
    [InlineData("SELECT id FROM t WHERE id = @ -1")]
    public void An_at_sign_that_is_an_operator_is_not_a_placeholder(string sql)
    {
        // PostgreSQL's operators are made of these characters, and reading one as a placeholder
        // would refuse a statement that has none.
        var binding = StatementBinding.Bind(sql, null, SqlDialect.Generic);

        Assert.True(binding.IsBound);
        Assert.Same(sql, binding.Sql);
    }

    /// <summary>
    /// Empty or whitespace-only text has no placeholder to leave unbound.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Text_with_no_statement_has_nothing_unbound(string sql)
    {
        var binding = StatementBinding.Bind(sql, null, SqlDialect.Generic);

        Assert.True(binding.IsBound);
        Assert.Same(sql, binding.Sql);
    }

    /// <summary>
    /// A placeholder name may continue with a dollar sign or an underscore.
    /// </summary>
    [Fact]
    public void A_placeholder_written_with_a_dollar_or_an_underscore_is_found()
    {
        Assert.Equal(
            "_private",
            StatementBinding.Bind("SELECT * FROM t WHERE a = @_private", null, SqlDialect.Generic).UnboundPlaceholder);
        Assert.Equal(
            "$value",
            StatementBinding.Bind("SELECT * FROM t WHERE a = @$value", null, SqlDialect.Generic).UnboundPlaceholder);
    }

    /// <summary>
    /// A database link reads as an unbound placeholder, so the statement is refused before rewrite
    /// on every dialect.
    /// </summary>
    [Theory]
    [InlineData(SqlDialect.Generic)]
    [InlineData(SqlDialect.Oracle)]
    [InlineData(SqlDialect.Db2)]
    public void A_dblink_is_read_as_a_placeholder_so_the_tool_refuses_it_before_any_rewrite(SqlDialect dialect)
    {
        // `t@dblink` is Oracle's database-link syntax, but `@dblink` names a value to the scan, so
        // a query using a database link is refused by name — before translation ever runs, and on
        // every engine, because this check is Core's and is dialect-independent.
        var binding = StatementBinding.Bind(
            "SELECT * FROM t@dblink",
            new Dictionary<string, object?>(),
            dialect);

        Assert.Equal("dblink", binding.UnboundPlaceholder);
        Assert.Empty(binding.Parameters);
    }

    /// <summary>
    /// Oracle rewrites a placeholder to a colon name and keeps named binding.
    /// </summary>
    [Fact]
    public void Oracle_respells_a_placeholder_with_a_colon_and_keeps_named_binding()
    {
        var supplied = new Dictionary<string, object?> { ["id"] = 7 };

        var binding = StatementBinding.Bind(
            "SELECT id FROM readings WHERE id = @id",
            supplied,
            SqlDialect.Oracle);

        Assert.True(binding.IsBound);
        Assert.False(binding.IsPositional);
        Assert.Equal("SELECT id FROM readings WHERE id = :id", binding.Sql);
        var parameter = Assert.Single(binding.Parameters);
        Assert.Equal("id", parameter.Name);
        Assert.Equal(7, parameter.Value);
    }

    /// <summary>
    /// Oracle rewrites every placeholder and keeps the caller's parameter names and order.
    /// </summary>
    [Fact]
    public void Oracle_respells_every_placeholder_and_keeps_the_caller_parameter_names()
    {
        var supplied = new Dictionary<string, object?> { ["b"] = "second", ["a"] = 1 };

        var binding = StatementBinding.Bind(
            "SELECT * FROM t WHERE a = @a AND b = @b",
            supplied,
            SqlDialect.Oracle);

        Assert.Equal("SELECT * FROM t WHERE a = :a AND b = :b", binding.Sql);
        Assert.Equal(new[] { "b", "a" }, binding.Parameters.Select(p => p.Name).ToArray());
        Assert.Equal(new object?[] { "second", 1 }, binding.Parameters.Select(p => p.Value).ToArray());
    }

    /// <summary>
    /// A placeholder inside a string literal is not rewritten.
    /// </summary>
    [Theory]
    [InlineData(SqlDialect.Oracle, "SELECT '@id' AS note FROM dual WHERE id = @id", "SELECT '@id' AS note FROM dual WHERE id = :id")]
    [InlineData(SqlDialect.Db2, "SELECT '@id' AS note FROM dual WHERE id = @id", "SELECT '@id' AS note FROM dual WHERE id = ?")]
    public void A_placeholder_inside_a_string_literal_is_left_alone(SqlDialect dialect, string sql, string expected)
    {
        var supplied = new Dictionary<string, object?> { ["id"] = 1 };

        var binding = StatementBinding.Bind(sql, supplied, dialect);

        Assert.Equal(expected, binding.Sql);
    }

    /// <summary>
    /// Quoted identifiers are left unchanged when the placeholder marker is rewritten.
    /// </summary>
    [Theory]
    [InlineData(SqlDialect.Oracle, "SELECT `@id` FROM t WHERE x = @x", "SELECT `@id` FROM t WHERE x = :x")]
    [InlineData(SqlDialect.Oracle, "SELECT \"@id\" FROM t WHERE x = @x", "SELECT \"@id\" FROM t WHERE x = :x")]
    [InlineData(SqlDialect.Db2, "SELECT `@id` FROM t WHERE x = @x", "SELECT `@id` FROM t WHERE x = ?")]
    [InlineData(SqlDialect.Db2, "SELECT \"@id\" FROM t WHERE x = @x", "SELECT \"@id\" FROM t WHERE x = ?")]
    public void Quoted_identifiers_are_skipped_when_the_marker_is_rewritten(SqlDialect dialect, string sql, string expected)
    {
        var supplied = new Dictionary<string, object?> { ["x"] = 1 };

        var binding = StatementBinding.Bind(sql, supplied, dialect);

        Assert.Equal(expected, binding.Sql);
    }

    /// <summary>
    /// Comments are left unchanged when the placeholder marker is rewritten.
    /// </summary>
    [Theory]
    [InlineData(SqlDialect.Oracle, "SELECT id FROM readings -- @commented\nWHERE id = @id", "SELECT id FROM readings -- @commented\nWHERE id = :id")]
    [InlineData(SqlDialect.Oracle, "SELECT id FROM readings /* @commented */ WHERE id = @id", "SELECT id FROM readings /* @commented */ WHERE id = :id")]
    [InlineData(SqlDialect.Db2, "SELECT id FROM readings -- @commented\nWHERE id = @id", "SELECT id FROM readings -- @commented\nWHERE id = ?")]
    [InlineData(SqlDialect.Db2, "SELECT id FROM readings /* @commented */ WHERE id = @id", "SELECT id FROM readings /* @commented */ WHERE id = ?")]
    public void Comments_are_skipped_when_the_marker_is_rewritten(SqlDialect dialect, string sql, string expected)
    {
        var supplied = new Dictionary<string, object?> { ["id"] = 1 };

        var binding = StatementBinding.Bind(sql, supplied, dialect);

        Assert.Equal(expected, binding.Sql);
    }

    /// <summary>
    /// Dialects without a rewrite leave the statement byte-for-byte unchanged and bind by name.
    /// </summary>
    [Theory]
    [InlineData(SqlDialect.Generic)]
    [InlineData(SqlDialect.PostgreSql)]
    [InlineData(SqlDialect.MsSql)]
    public void Other_dialects_leave_the_statement_byte_for_byte_unchanged_with_named_binding(SqlDialect dialect)
    {
        const string sql = "SELECT id FROM readings WHERE id = @id AND label = @label";
        var supplied = new Dictionary<string, object?> { ["label"] = "beta", ["id"] = 2 };

        var binding = StatementBinding.Bind(sql, supplied, dialect);

        Assert.True(binding.IsBound);
        Assert.False(binding.IsPositional);
        Assert.Same(sql, binding.Sql);
        Assert.Equal(new[] { "label", "id" }, binding.Parameters.Select(p => p.Name).ToArray());
        Assert.Equal(new object?[] { "beta", 2 }, binding.Parameters.Select(p => p.Value).ToArray());
    }

    /// <summary>
    /// Db2 rewrites placeholders to positional markers and orders values by placeholder appearance.
    /// </summary>
    [Fact]
    public void Db2_rewrites_placeholders_to_positional_markers_in_placeholder_order()
    {
        const string sql = "SELECT label FROM readings WHERE id > @min_id AND id < @max_id";
        var supplied = new Dictionary<string, object?> { ["max_id"] = 4, ["min_id"] = 1 };

        var binding = StatementBinding.Bind(sql, supplied, SqlDialect.Db2);

        Assert.True(binding.IsBound);
        Assert.True(binding.IsPositional);
        Assert.Equal("SELECT label FROM readings WHERE id > ? AND id < ?", binding.Sql);
        Assert.Equal(new[] { "min_id", "max_id" }, binding.Parameters.Select(p => p.Name).ToArray());
        Assert.Equal(new object?[] { 1, 4 }, binding.Parameters.Select(p => p.Value).ToArray());
    }

    /// <summary>
    /// Db2 adds the value once for each occurrence of a repeated placeholder.
    /// </summary>
    [Fact]
    public void Db2_expands_a_repeated_placeholder_once_per_occurrence()
    {
        const string sql = "SELECT * FROM t WHERE a = @id OR b = @id AND c = @other";
        var supplied = new Dictionary<string, object?> { ["other"] = "x", ["id"] = 7 };

        var binding = StatementBinding.Bind(sql, supplied, SqlDialect.Db2);

        Assert.Equal("SELECT * FROM t WHERE a = ? OR b = ? AND c = ?", binding.Sql);
        Assert.Equal(new[] { "id", "id", "other" }, binding.Parameters.Select(p => p.Name).ToArray());
        Assert.Equal(new object?[] { 7, 7, "x" }, binding.Parameters.Select(p => p.Value).ToArray());
    }

    /// <summary>
    /// Db2 matches each placeholder to its supplied value ignoring case.
    /// </summary>
    [Fact]
    public void Db2_looks_up_the_supplied_value_ignoring_case()
    {
        const string sql = "SELECT * FROM t WHERE a = @id OR b = @ID";
        var supplied = new Dictionary<string, object?> { ["Id"] = 9 };

        var binding = StatementBinding.Bind(sql, supplied, SqlDialect.Db2);

        Assert.True(binding.IsBound);
        Assert.Equal(new object?[] { 9, 9 }, binding.Parameters.Select(p => p.Value).ToArray());
    }

    /// <summary>
    /// Db2 leaves a statement with no placeholder unchanged and binds nothing.
    /// </summary>
    [Fact]
    public void Db2_returns_a_statement_with_no_placeholder_unchanged_and_binds_nothing()
    {
        const string sql = "SELECT id FROM readings";
        var supplied = new Dictionary<string, object?> { ["id"] = 1 };

        var binding = StatementBinding.Bind(sql, supplied, SqlDialect.Db2);

        Assert.True(binding.IsBound);
        Assert.Same(sql, binding.Sql);
        Assert.Empty(binding.Parameters);
    }

    /// <summary>
    /// Named-binding dialects keep the supplied parameters in the given order and shape.
    /// </summary>
    [Theory]
    [InlineData(SqlDialect.Generic)]
    [InlineData(SqlDialect.PostgreSql)]
    [InlineData(SqlDialect.MsSql)]
    [InlineData(SqlDialect.Oracle)]
    public void Named_dialects_keep_the_supplied_parameters_as_given(SqlDialect dialect)
    {
        const string sql = "SELECT id FROM readings";
        var supplied = new Dictionary<string, object?> { ["b"] = 2, ["a"] = 1 };

        var binding = StatementBinding.Bind(sql, supplied, dialect);

        Assert.Same(sql, binding.Sql);
        Assert.Equal(new[] { "b", "a" }, binding.Parameters.Select(p => p.Name).ToArray());
        Assert.Equal(new object?[] { 2, 1 }, binding.Parameters.Select(p => p.Value).ToArray());
    }

    /// <summary>
    /// A null statement is rejected.
    /// </summary>
    [Fact]
    public void Binding_rejects_a_missing_statement()
    {
        Assert.Throws<ArgumentNullException>(
            () => StatementBinding.Bind(null!, null, SqlDialect.Generic));
    }

    /// <summary>
    /// A dialect value with no declaration is rejected.
    /// </summary>
    [Fact]
    public void Binding_rejects_a_dialect_with_no_declaration()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => StatementBinding.Bind("SELECT 1", null, (SqlDialect)999));
    }
}
