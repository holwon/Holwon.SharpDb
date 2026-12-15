using SharpDb.Abstractions.Schema;

namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// A table's columns and primary key as one engine's combined read reported them, before name
/// folding, comment normalisation and engine column adjustment.
/// </summary>
/// <param name="Columns">The columns in declaration order.</param>
/// <param name="PrimaryKey">The primary key's column names, in key order.</param>
internal sealed record ColumnsAndPrimaryKey(
    IReadOnlyList<ColumnInfo> Columns,
    IReadOnlyList<string> PrimaryKey);
