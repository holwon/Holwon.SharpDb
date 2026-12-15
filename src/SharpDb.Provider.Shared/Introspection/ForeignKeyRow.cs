namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// One row a foreign-key query read: one column of one constraint, with its action codes still
/// undecoded so the shared grouping can apply the engine's code tables.
/// </summary>
/// <param name="Name">The constraint's name, or a synthesized group name.</param>
/// <param name="LocalColumn">The referencing column's name.</param>
/// <param name="ReferencedTable">The table the constraint points at.</param>
/// <param name="ReferencedColumn">The referenced column, or <see langword="null"/> when implicit.</param>
/// <param name="OnDeleteCode">The catalog's delete-action code.</param>
/// <param name="OnUpdateCode">The catalog's update-action code.</param>
internal sealed record ForeignKeyRow(
    string Name,
    string LocalColumn,
    string ReferencedTable,
    string? ReferencedColumn,
    string OnDeleteCode,
    string OnUpdateCode);
