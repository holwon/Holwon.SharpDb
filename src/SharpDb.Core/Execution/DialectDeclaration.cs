using SqlParser.Dialects;
using SharpDb.Abstractions;

namespace SharpDb.Core.Execution;

/// <summary>
/// Core's single per-dialect declaration: the parser dialect a statement is read under and the
/// way Core spells and binds its placeholders.
/// </summary>
/// <remarks>
/// A Provider contributes a <see cref="SqlDialect"/> value as policy data (ADR 0013); this table
/// turns that value into the two behaviours Core owns. The Guard reads every statement under
/// <see cref="ParserDialect"/>, and <see cref="StatementBinding"/> rewrites markers and orders
/// values according to <see cref="Placeholders"/>. Adding a database type is therefore a single
/// edit here plus the enum value in Abstractions — the execution path itself does not change
/// (ADR 0015).
/// <para>
/// The parser this project pins has no Oracle or Db2 dialect of its own, so both are read under the
/// generic dialect: measured, it parses their ordinary read-only SQL, and the accepted cost is a
/// class of mis-refusals that loses functionality rather than safety (ADR 0005). An unknown value
/// throws instead of falling back to a dialect nobody chose, because nothing outside this
/// repository constructs a policy (ADR 0013).
/// </para>
/// </remarks>
internal sealed class DialectDeclaration
{
    /// <summary>
    /// MySQL, MariaDB and SQLite: the generic parser, named <c>@name</c> binding.
    /// </summary>
    private static readonly DialectDeclaration GenericDeclaration =
        new(new GenericDialect(), PlaceholderStyle.NamedAt);

    /// <summary>
    /// PostgreSQL: its own parser, named <c>@name</c> binding.
    /// </summary>
    private static readonly DialectDeclaration PostgreSqlDeclaration =
        new(new PostgreSqlDialect(), PlaceholderStyle.NamedAt);

    /// <summary>
    /// Oracle: the generic parser, named binding with the <c>:name</c> marker.
    /// </summary>
    private static readonly DialectDeclaration OracleDeclaration =
        new(new GenericDialect(), PlaceholderStyle.NamedColon);

    /// <summary>
    /// SQL Server: its own parser, named <c>@name</c> binding.
    /// </summary>
    private static readonly DialectDeclaration MsSqlDeclaration =
        new(new MsSqlDialect(), PlaceholderStyle.NamedAt);

    /// <summary>
    /// Db2: the generic parser, positional binding with the <c>?</c> marker.
    /// </summary>
    private static readonly DialectDeclaration Db2Declaration =
        new(new GenericDialect(), PlaceholderStyle.Positional);

    private DialectDeclaration(Dialect parserDialect, PlaceholderStyle placeholders)
    {
        ParserDialect = parserDialect;
        Placeholders = placeholders;
    }

    /// <summary>
    /// The parser dialect statements of this engine are read under.
    /// </summary>
    public Dialect ParserDialect { get; }

    /// <summary>
    /// How Core spells and binds the placeholders in a statement of this engine.
    /// </summary>
    public PlaceholderStyle Placeholders { get; }

    /// <summary>
    /// Looks up the declaration for a dialect value.
    /// </summary>
    /// <param name="dialect">The value a Provider's policy declares.</param>
    /// <returns>The declaration for that dialect.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one Core knows.</exception>
    public static DialectDeclaration For(SqlDialect dialect) => dialect switch
    {
        SqlDialect.Generic => GenericDeclaration,
        SqlDialect.PostgreSql => PostgreSqlDeclaration,
        SqlDialect.Oracle => OracleDeclaration,
        SqlDialect.MsSql => MsSqlDeclaration,
        SqlDialect.Db2 => Db2Declaration,
        _ => throw new ArgumentOutOfRangeException(
            nameof(dialect),
            dialect,
            "No dialect declaration exists for this value."),
    };
}

/// <summary>
/// How Core spells and binds a dialect's placeholders.
/// </summary>
internal enum PlaceholderStyle
{
    /// <summary>
    /// Keep <c>@name</c> as written and bind values by name.
    /// </summary>
    NamedAt,

    /// <summary>
    /// Respell <c>@name</c> as <c>:name</c> and bind values by name.
    /// </summary>
    NamedColon,

    /// <summary>
    /// Replace every <c>@name</c> with <c>?</c> and bind values by position, in occurrence order.
    /// </summary>
    Positional,
}
