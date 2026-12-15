using System.Data.Common;
using SharpDb.Abstractions.Schema;

namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// The shared text rules for introspection: comments the catalog left blank are absent, a view's
/// kind placeholder is not a comment, empty defaults become absent where an engine says so, and
/// database NULL reads as <see langword="null"/>.
/// </summary>
internal static class IntrospectionText
{
    /// <summary>
    /// Reads a nullable text cell.
    /// </summary>
    /// <param name="reader">The reader positioned on a row.</param>
    /// <param name="ordinal">The cell's position.</param>
    /// <returns>The stored text, or <see langword="null"/> when the cell is NULL.</returns>
    internal static string? ReadString(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    /// <summary>
    /// Treats a comment with no visible text as absent, keeping real text exactly as stored.
    /// </summary>
    /// <param name="comment">The comment the catalog reported.</param>
    /// <returns>The comment, or <see langword="null"/> when it says nothing.</returns>
    internal static string? Comment(string? comment) =>
        string.IsNullOrWhiteSpace(comment) ? null : comment;

    /// <summary>
    /// Applies the shared comment rule plus an engine's view-kind placeholder rule.
    /// </summary>
    /// <param name="comment">The comment the catalog reported.</param>
    /// <param name="type">The kind of object the comment belongs to.</param>
    /// <param name="ignoredViewComment">
    /// The literal a catalog fills in for a view that cannot carry a comment, or <see langword="null"/>
    /// when the engine has no such placeholder.
    /// </param>
    /// <returns>The comment, or <see langword="null"/> when it says nothing.</returns>
    internal static string? ObjectComment(
        string? comment,
        TableType type,
        string? ignoredViewComment)
    {
        if (string.IsNullOrWhiteSpace(comment))
        {
            return null;
        }

        return type == TableType.View
            && ignoredViewComment is not null
            && comment.Trim().Equals(ignoredViewComment, StringComparison.OrdinalIgnoreCase)
                ? null
                : comment;
    }

    /// <summary>
    /// Treats empty or whitespace-only text as absent without trimming real text.
    /// </summary>
    /// <param name="text">The stored text.</param>
    /// <returns>The text, or <see langword="null"/> when it has no visible characters.</returns>
    internal static string? EmptyText(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>
    /// Treats whitespace-only text as absent and trims trailing whitespace from real text.
    /// </summary>
    /// <param name="text">The stored text.</param>
    /// <returns>The trimmed text, or <see langword="null"/> when it has no visible characters.</returns>
    internal static string? TrimmedEmptyText(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.TrimEnd();
}
