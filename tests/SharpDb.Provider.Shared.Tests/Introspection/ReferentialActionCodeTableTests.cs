using SharpDb.Abstractions.Schema;
using SharpDb.Provider.Shared.Introspection;

namespace SharpDb.Provider.Shared.Tests.Introspection;

/// <summary>
/// What the shared referential-action vocabulary accepts and how it rejects codes outside it.
/// </summary>
public sealed class ReferentialActionCodeTableTests
{
    /// <summary>
    /// The standard word table recognises all five SQL-standard actions regardless of case.
    /// </summary>
    [Theory]
    [InlineData("CASCADE", ForeignKeyAction.Cascade)]
    [InlineData("cascade", ForeignKeyAction.Cascade)]
    [InlineData("SET NULL", ForeignKeyAction.SetNull)]
    [InlineData("set default", ForeignKeyAction.SetDefault)]
    [InlineData("Restrict", ForeignKeyAction.Restrict)]
    [InlineData("NO ACTION", ForeignKeyAction.NoAction)]
    public void Standard_decodes_each_of_the_five_actions_ignoring_case(
        string code,
        ForeignKeyAction expected)
    {
        Assert.Equal(expected, ReferentialActionCodeTable.Standard.Decode(code));
    }

    /// <summary>
    /// A code outside the table fails loudly rather than silently becoming NoAction.
    /// </summary>
    [Fact]
    public void Unknown_code_throws_with_the_tables_parameter_name_and_message()
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => ReferentialActionCodeTable.Standard.Decode("BOGUS"));

        Assert.Equal("action", exception.ParamName);
        Assert.Equal("BOGUS", exception.ActualValue);
        Assert.Contains("Unknown referential action.", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An engine table keeps its own comparer, parameter name and failure wording.
    /// </summary>
    [Fact]
    public void Engine_code_table_uses_its_own_comparer_and_failure_wording()
    {
        var table = ReferentialActionCodeTable.ForCodes(
            StringComparer.Ordinal,
            parameterName: "code",
            message: "PostgreSQL reported a foreign key action this Provider does not know.",
            ("a", ForeignKeyAction.NoAction),
            ("c", ForeignKeyAction.Cascade));

        Assert.Equal(ForeignKeyAction.NoAction, table.Decode("a"));
        Assert.Equal(ForeignKeyAction.Cascade, table.Decode("c"));

        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => table.Decode("C"));
        Assert.Equal("code", exception.ParamName);
        Assert.Equal("C", exception.ActualValue);
        Assert.Contains(
            "PostgreSQL reported a foreign key action this Provider does not know.",
            exception.Message,
            StringComparison.Ordinal);
    }
}
