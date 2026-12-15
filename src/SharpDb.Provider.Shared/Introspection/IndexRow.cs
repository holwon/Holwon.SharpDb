namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// One row an index query read: one column of one index, with a <see langword="null"/> column
/// when the catalog reports an expression the Schema model cannot name.
/// </summary>
/// <param name="Name">The index's name.</param>
/// <param name="IsUnique">Whether the index enforces uniqueness.</param>
/// <param name="Column">The indexed column's name, or <see langword="null"/> for an expression.</param>
internal sealed record IndexRow(string Name, bool IsUnique, string? Column);
