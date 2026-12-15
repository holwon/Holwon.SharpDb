using SharpDb.Abstractions.Schema;

namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// One engine's table of foreign-key action codes, decoded with the shared failure convention:
/// a code outside the table throws rather than silently becoming <see cref="ForeignKeyAction.NoAction"/>.
/// </summary>
/// <remarks>
/// The five action names are the SQL standard's, so <see cref="Standard"/> is the shared vocabulary
/// MySQL, MariaDB and SQLite report. Engines whose catalogs use letters or underscore forms build
/// their own table with <see cref="ForCodes"/> and keep their own exception wording.
/// </remarks>
internal sealed class ReferentialActionCodeTable
{
    /// <summary>
    /// The SQL-standard word table, matching action names case-insensitively.
    /// </summary>
    internal static readonly ReferentialActionCodeTable Standard = ForCodes(
        StringComparer.OrdinalIgnoreCase,
        parameterName: "action",
        message: "Unknown referential action.",
        ("CASCADE", ForeignKeyAction.Cascade),
        ("SET NULL", ForeignKeyAction.SetNull),
        ("SET DEFAULT", ForeignKeyAction.SetDefault),
        ("RESTRICT", ForeignKeyAction.Restrict),
        ("NO ACTION", ForeignKeyAction.NoAction));

    /// <summary>
    /// The codes this table recognises.
    /// </summary>
    private readonly Dictionary<string, ForeignKeyAction> _actions;

    /// <summary>
    /// The exception parameter name used when a code is not recognised.
    /// </summary>
    private readonly string _parameterName;

    /// <summary>
    /// The exception message used when a code is not recognised.
    /// </summary>
    private readonly string _message;

    /// <summary>
    /// Creates a table from an engine's codes.
    /// </summary>
    /// <param name="actions">The codes and the actions they name.</param>
    /// <param name="parameterName">The parameter name for an unknown code's exception.</param>
    /// <param name="message">The message for an unknown code's exception.</param>
    private ReferentialActionCodeTable(
        Dictionary<string, ForeignKeyAction> actions,
        string parameterName,
        string message)
    {
        _actions = actions;
        _parameterName = parameterName;
        _message = message;
    }

    /// <summary>
    /// Builds a table from one engine's codes.
    /// </summary>
    /// <param name="comparer">How codes are compared.</param>
    /// <param name="parameterName">The parameter name for an unknown code's exception.</param>
    /// <param name="message">The message for an unknown code's exception.</param>
    /// <param name="codes">The codes and the actions they name.</param>
    /// <returns>The table.</returns>
    internal static ReferentialActionCodeTable ForCodes(
        StringComparer comparer,
        string parameterName,
        string message,
        params (string Code, ForeignKeyAction Action)[] codes)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        ArgumentNullException.ThrowIfNull(parameterName);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(codes);

        var actions = new Dictionary<string, ForeignKeyAction>(comparer);
        foreach (var (code, action) in codes)
        {
            actions.Add(code, action);
        }

        return new ReferentialActionCodeTable(actions, parameterName, message);
    }

    /// <summary>
    /// Decodes one action code.
    /// </summary>
    /// <param name="code">The code the catalog reported.</param>
    /// <returns>The action the Schema model names.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The code is outside this engine's vocabulary, which means the mapping needs extending.
    /// </exception>
    internal ForeignKeyAction Decode(string code) =>
        _actions.TryGetValue(code, out var action)
            ? action
            : throw new ArgumentOutOfRangeException(_parameterName, code, _message);
}
