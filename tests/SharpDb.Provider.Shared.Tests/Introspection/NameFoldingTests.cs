using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.Shared.Tests.Introspection;

/// <summary>
/// The shared name-folding rules used by engines whose catalogs uppercase unquoted names.
/// </summary>
public sealed class NameFoldingTests
{
    /// <summary>
    /// A name stored entirely in uppercase letters is reported lowercase.
    /// </summary>
    [Theory]
    [InlineData("USERS", "users")]
    [InlineData("ORDER_ITEMS_2", "order_items_2")]
    [InlineData("123", "123")]
    public void FoldUppercaseUnquoted_folds_an_unquoted_uppercase_name(string stored, string expected)
    {
        Assert.Equal(expected, NameFolding.FoldUppercaseUnquoted(stored));
    }

    /// <summary>
    /// A quoted identifier that carries any lowercase letter is reported exactly as stored.
    /// </summary>
    [Theory]
    [InlineData("MixedCase", "MixedCase")]
    [InlineData("users", "users")]
    public void FoldUppercaseUnquoted_preserves_a_quoted_name(string stored, string expected)
    {
        Assert.Equal(expected, NameFolding.FoldUppercaseUnquoted(stored));
    }
}
