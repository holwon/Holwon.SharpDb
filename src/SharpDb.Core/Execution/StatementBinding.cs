using System.Text;
using SharpDb.Abstractions;

namespace SharpDb.Core.Execution;

/// <summary>
/// Binds a caller's statement to its values: one lexical scan finds every <c>@name</c>
/// placeholder, proves each has a supplied value, respells the marker for the engine that needs
/// another spelling, and produces the values in placeholder-occurrence order.
/// </summary>
/// <remarks>
/// The scan is the one place a placeholder is recognised, so the three answers cannot disagree: a
/// <c>@name</c> inside a string literal, a quoted identifier or a comment is data or prose and is
/// left alone for the unbound check, the rewrite and the binding alike.
/// <para>
/// A forgotten value is refused here rather than left to the Driver, because the engines disagree
/// about an unbound placeholder — measured, SQLite raises <c>InvalidOperationException</c>, MySQL
/// raises its own exception, and PostgreSQL parses the leftover <c>@</c> as its absolute-value
/// operator and returns rows the caller never asked for. The name comparison ignores case because
/// the Drivers' binding does, and the first missing name is reported.
/// </para>
/// <para>
/// What the engine needs comes from Core's <see cref="DialectDeclaration"/>: Oracle respells
/// <c>@name</c> as <c>:name</c> and keeps named binding; Db2 replaces every <c>@name</c> with
/// <c>?</c> and binds by position, expanding a repeated name once per occurrence (ADR 0015,
/// ADR 0019); every other dialect keeps the statement byte for byte and its named binding.
/// </para>
/// </remarks>
public sealed class StatementBinding
{
    private StatementBinding(
        string? unboundPlaceholder,
        string sql,
        IReadOnlyList<BoundParameter> parameters,
        bool isPositional)
    {
        UnboundPlaceholder = unboundPlaceholder;
        Sql = sql;
        Parameters = parameters;
        IsPositional = isPositional;
    }

    /// <summary>
    /// The first placeholder the caller supplied no value for, or <see langword="null"/> when
    /// every placeholder is bound.
    /// </summary>
    /// <value>
    /// The missing placeholder's name without its marker, or <see langword="null"/> when
    /// <see cref="IsBound"/> is <see langword="true"/>.
    /// </value>
    public string? UnboundPlaceholder { get; }

    /// <summary>
    /// Whether every placeholder in the statement has a supplied value.
    /// </summary>
    public bool IsBound => UnboundPlaceholder is null;

    /// <summary>
    /// The statement to hand to the Driver.
    /// </summary>
    /// <value>
    /// The rewritten statement when bound; otherwise the caller's text unchanged, because no
    /// statement is run.
    /// </value>
    public string Sql { get; }

    /// <summary>
    /// The values to bind, in the order a positional Driver needs.
    /// </summary>
    /// <value>
    /// For a positional dialect, one entry per placeholder occurrence in statement order, with a
    /// repeated name expanded once per occurrence. For a named dialect, the caller's supplied
    /// names and values as given. Empty when unbound or when there is nothing to bind.
    /// </value>
    public IReadOnlyList<BoundParameter> Parameters { get; }

    /// <summary>
    /// Whether <see cref="Parameters"/> are paired with the statement's markers by position rather
    /// than by name.
    /// </summary>
    public bool IsPositional { get; }

    /// <summary>
    /// Binds a statement for the dialect an engine declares.
    /// </summary>
    /// <param name="sql">The statement's text, exactly as the caller wrote it.</param>
    /// <param name="parameters">The values the caller sent, keyed by name without its <c>@</c>.</param>
    /// <param name="dialect">The dialect the selected Provider's policy declares.</param>
    /// <returns>The binding, carrying either the rewritten statement and ordered values or the name of the first unbound placeholder.</returns>
    /// <exception cref="ArgumentNullException">The statement is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dialect has no declaration.</exception>
    public static StatementBinding Bind(
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        SqlDialect dialect)
    {
        ArgumentNullException.ThrowIfNull(sql);

        var declaration = DialectDeclaration.For(dialect);
        var isPositional = declaration.Placeholders == PlaceholderStyle.Positional;
        var placeholders = Scan(sql);
        var lookup = LookupOf(parameters);

        foreach (var placeholder in placeholders)
        {
            if (lookup is null || !lookup.ContainsKey(placeholder.Name))
            {
                return Unbound(placeholder.Name, sql, isPositional);
            }
        }

        var boundSql = Rewrite(sql, placeholders, declaration.Placeholders);
        var boundParameters = BindParameters(placeholders, parameters, lookup, declaration.Placeholders);

        return new StatementBinding(null, boundSql, boundParameters, isPositional);
    }

    /// <summary>
    /// Builds the case-insensitive lookup the unbound check and positional binding share.
    /// </summary>
    /// <param name="parameters">The caller's values, or <see langword="null"/>.</param>
    /// <returns>The lookup, or <see langword="null"/> when the caller sent none.</returns>
    /// <remarks>
    /// A name comparison that ignored case only for the unbound check would refuse no statement
    /// and still bind the wrong value on Db2, so both use this one lookup. First spelling wins when
    /// a caller supplies two keys differing only in case.
    /// </remarks>
    private static Dictionary<string, object?>? LookupOf(IReadOnlyDictionary<string, object?>? parameters)
    {
        if (parameters is null)
        {
            return null;
        }

        var lookup = new Dictionary<string, object?>(parameters.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in parameters)
        {
            lookup.TryAdd(name, value);
        }

        return lookup;
    }

    /// <summary>
    /// Builds the values for a bound statement in the shape its dialect binds.
    /// </summary>
    /// <param name="placeholders">The placeholders in occurrence order.</param>
    /// <param name="parameters">The caller's values, or <see langword="null"/>.</param>
    /// <param name="lookup">The case-insensitive lookup of the same values.</param>
    /// <param name="style">How the dialect spells and binds placeholders.</param>
    /// <returns>The values to hand to the Driver.</returns>
    private static IReadOnlyList<BoundParameter> BindParameters(
        IReadOnlyList<PlaceholderSpan> placeholders,
        IReadOnlyDictionary<string, object?>? parameters,
        Dictionary<string, object?>? lookup,
        PlaceholderStyle style)
    {
        if (style == PlaceholderStyle.Positional)
        {
            if (placeholders.Count == 0)
            {
                return Array.Empty<BoundParameter>();
            }

            var ordered = new List<BoundParameter>(placeholders.Count);
            foreach (var placeholder in placeholders)
            {
                // The unbound pass above proved every name is present, so lookup is non-null and
                // the value is found.
                lookup!.TryGetValue(placeholder.Name, out var value);
                ordered.Add(new BoundParameter(placeholder.Name, value));
            }

            return ordered;
        }

        if (parameters is null || parameters.Count == 0)
        {
            return Array.Empty<BoundParameter>();
        }

        var named = new List<BoundParameter>(parameters.Count);
        foreach (var (name, value) in parameters)
        {
            named.Add(new BoundParameter(name, value));
        }

        return named;
    }

    /// <summary>
    /// Rewrites the markers that need another spelling, using the placeholders the scan found.
    /// </summary>
    /// <param name="sql">The caller's statement.</param>
    /// <param name="placeholders">The placeholders in occurrence order.</param>
    /// <param name="style">How the dialect spells placeholders.</param>
    /// <returns>The statement to hand to the Driver; the same instance when nothing changes.</returns>
    private static string Rewrite(
        string sql,
        IReadOnlyList<PlaceholderSpan> placeholders,
        PlaceholderStyle style)
    {
        if (placeholders.Count == 0 || style == PlaceholderStyle.NamedAt)
        {
            return sql;
        }

        var rewritten = new StringBuilder(sql.Length);
        var copied = 0;
        foreach (var placeholder in placeholders)
        {
            rewritten.Append(sql, copied, placeholder.Start - copied);
            if (style == PlaceholderStyle.NamedColon)
            {
                rewritten.Append(':');
                rewritten.Append(placeholder.Name);
            }
            else
            {
                rewritten.Append('?');
            }

            copied = placeholder.Start + placeholder.Length;
        }

        rewritten.Append(sql, copied, sql.Length - copied);

        return rewritten.ToString();
    }

    /// <summary>
    /// Creates the answer for a statement with a placeholder that has no value.
    /// </summary>
    /// <param name="unboundPlaceholder">The first missing placeholder's name.</param>
    /// <param name="sql">The caller's statement, unchanged.</param>
    /// <param name="isPositional">Whether the dialect binds by position.</param>
    /// <returns>The unbound answer.</returns>
    private static StatementBinding Unbound(string unboundPlaceholder, string sql, bool isPositional) =>
        new(unboundPlaceholder, sql, Array.Empty<BoundParameter>(), isPositional);

    /// <summary>
    /// Reads the placeholders out of a statement's text in one lexical pass, with where each one
    /// sits.
    /// </summary>
    /// <param name="sql">The statement's text.</param>
    /// <returns>The placeholders, in the order they appear.</returns>
    private static List<PlaceholderSpan> Scan(string sql)
    {
        var found = new List<PlaceholderSpan>();
        var index = 0;
        while (index < sql.Length)
        {
            var current = sql[index];

            switch (current)
            {
                // A quoted string holds data. Both the doubled quote and the backslash escape are
                // honoured, because the engines accept both and either can hide a quote.
                case '\'':
                case '"':
                case '`':
                    index = SkipQuoted(sql, index, current);
                    continue;

                // A comment holds prose: "--" to end of line, or "/*" to the closing marker.
                case '-' when index + 1 < sql.Length && sql[index + 1] == '-':
                    index = SkipLine(sql, index + 2);
                    continue;

                case '/' when index + 1 < sql.Length && sql[index + 1] == '*':
                    index = SkipBlock(sql, index + 2);
                    continue;

                case '@':
                    if (StartOfName(sql, index + 1) is { } name)
                    {
                        found.Add(new PlaceholderSpan(index, name.Length + 1, name));
                        index += name.Length + 1;
                        continue;
                    }

                    index++;
                    continue;

                default:
                    index++;
                    continue;
            }
        }

        return found;
    }

    /// <summary>
    /// One placeholder's position in a statement's text.
    /// </summary>
    /// <param name="Start">The index of the <c>@</c> that begins it.</param>
    /// <param name="Length">How many characters it occupies, the marker and the name together.</param>
    /// <param name="Name">The name, without its <c>@</c>.</param>
    private readonly record struct PlaceholderSpan(int Start, int Length, string Name);

    /// <summary>
    /// Reads the placeholder name starting at a position, when one does.
    /// </summary>
    /// <param name="sql">The statement's text.</param>
    /// <param name="start">The position just after the <c>@</c>.</param>
    /// <returns>The name, or <see langword="null"/> when the <c>@</c> is not the start of one.</returns>
    /// <remarks>
    /// A name starts with a letter, an underscore or a dollar sign — never a digit, which is what
    /// keeps arithmetic such as <c>@ -3</c> out, and never another <c>@</c>, which is what keeps
    /// PostgreSQL's <c>@@</c> text-search operator and the <c>@&gt;</c> family of operators out.
    /// What remains is the documented <c>@name</c> spelling, and a lone <c>@</c> used as an
    /// operator directly against an identifier is read as a placeholder — accepted deliberately,
    /// because a caller who means the operator can write it with a space, while a caller who
    /// forgot a value has no other way to be told.
    /// </remarks>
    private static string? StartOfName(string sql, int start)
    {
        if (start >= sql.Length || !IsNameStart(sql[start]))
        {
            return null;
        }

        var end = start + 1;
        while (end < sql.Length && IsNameCharacter(sql[end]))
        {
            end++;
        }

        return sql[start..end];
    }

    /// <summary>
    /// Whether a character may begin a placeholder's name.
    /// </summary>
    /// <param name="value">The character.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    private static bool IsNameStart(char value) =>
        char.IsLetter(value) || value is '_' or '$';

    /// <summary>
    /// Whether a character may continue a placeholder's name.
    /// </summary>
    /// <param name="value">The character.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    private static bool IsNameCharacter(char value) =>
        IsNameStart(value) || char.IsDigit(value);

    /// <summary>
    /// Advances past a quoted run.
    /// </summary>
    /// <param name="sql">The statement's text.</param>
    /// <param name="start">The position of the opening quote.</param>
    /// <param name="quote">The quote character that opened it.</param>
    /// <returns>The position just after the closing quote, or the end of the text.</returns>
    /// <remarks>
    /// An unterminated run consumes the rest of the text, which is the safe direction: the Guard
    /// refuses a statement it cannot parse, so by the time this runs the text is known to be a
    /// statement — and treating the tail as quoted can only hide a placeholder, never invent one.
    /// </remarks>
    private static int SkipQuoted(string sql, int start, char quote)
    {
        var index = start + 1;
        while (index < sql.Length)
        {
            if (sql[index] == '\\' && index + 1 < sql.Length)
            {
                index += 2;
                continue;
            }

            if (sql[index] != quote)
            {
                index++;
                continue;
            }

            // A doubled quote is an escaped quote inside the run, not the end of it.
            if (index + 1 < sql.Length && sql[index + 1] == quote)
            {
                index += 2;
                continue;
            }

            return index + 1;
        }

        return index;
    }

    /// <summary>
    /// Advances past a line comment.
    /// </summary>
    /// <param name="sql">The statement's text.</param>
    /// <param name="start">The position just after the opening marker.</param>
    /// <returns>The position of the next line's first character, or the end of the text.</returns>
    private static int SkipLine(string sql, int start)
    {
        var newline = sql.IndexOf('\n', start);

        return newline < 0 ? sql.Length : newline + 1;
    }

    /// <summary>
    /// Advances past a block comment.
    /// </summary>
    /// <param name="sql">The statement's text.</param>
    /// <param name="start">The position just after the opening marker.</param>
    /// <returns>The position just after the closing marker, or the end of the text.</returns>
    /// <remarks>
    /// The engines do not nest block comments, so the first closing marker ends the run.
    /// </remarks>
    private static int SkipBlock(string sql, int start)
    {
        var end = sql.IndexOf("*/", start, StringComparison.Ordinal);

        return end < 0 ? sql.Length : end + 2;
    }
}
