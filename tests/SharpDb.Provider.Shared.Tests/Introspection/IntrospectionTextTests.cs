using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Introspection;
using SharpDb.Provider.Shared.Tests.Fakes;

namespace SharpDb.Provider.Shared.Tests.Introspection;

/// <summary>
/// The shared comment and empty-text normalisation rules, exercised through a fake reader.
/// </summary>
public sealed class IntrospectionTextTests
{
    /// <summary>
    /// A comment is absent when the database stored null, an empty string or only whitespace.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Comment_treats_null_empty_and_whitespace_as_absent(string? stored)
    {
        Assert.Null(IntrospectionText.Comment(stored));
    }

    /// <summary>
    /// A comment that carries text is kept exactly as stored, without trimming.
    /// </summary>
    [Fact]
    public void Comment_preserves_the_stored_text()
    {
        Assert.Equal("  a table comment  ", IntrospectionText.Comment("  a table comment  "));
    }

    /// <summary>
    /// The object comment rule ignores MySQL's view-kind placeholder, for views only.
    /// </summary>
    [Theory]
    [InlineData(TableType.View, "VIEW", null)]
    [InlineData(TableType.View, " view ", null)]
    [InlineData(TableType.View, "a view comment", "a view comment")]
    [InlineData(TableType.Table, "VIEW", "VIEW")]
    [InlineData(TableType.View, "  ", null)]
    public void ObjectComment_suppresses_the_view_placeholder_only_on_views(
        TableType type,
        string stored,
        string? expected)
    {
        Assert.Equal(expected, IntrospectionText.ObjectComment(stored, type, "VIEW"));
    }

    /// <summary>
    /// An empty-text rule turns whitespace into absent without altering real text.
    /// </summary>
    [Fact]
    public void EmptyText_turns_whitespace_into_absent_without_trimming()
    {
        Assert.Null(IntrospectionText.EmptyText("  "));
        Assert.Equal("  value", IntrospectionText.EmptyText("  value"));
    }

    /// <summary>
    /// Trailing whitespace is trimmed and a whitespace-only default becomes absent.
    /// </summary>
    [Fact]
    public void TrimmedEmptyText_trims_the_end_and_turns_whitespace_into_absent()
    {
        Assert.Null(IntrospectionText.TrimmedEmptyText("  \t"));
        Assert.Equal("  value", IntrospectionText.TrimmedEmptyText("  value  \r\n"));
    }

    /// <summary>
    /// Reading a text cell maps the database's NULL to null and keeps an empty string as stored.
    /// </summary>
    [Fact]
    public void ReadString_maps_database_null_to_null_and_preserves_empty_text()
    {
        var reader = new FakeDbDataReader(["a", "b", "c"], [null, "", "value"]);
        Assert.True(reader.Read());

        Assert.Null(IntrospectionText.ReadString(reader, 0));
        Assert.Equal(string.Empty, IntrospectionText.ReadString(reader, 1));
        Assert.Equal("value", IntrospectionText.ReadString(reader, 2));
    }
}
