using SharpDb.Abstractions.Schema;

namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// One engine's introspection statements. Each engine keeps its own SQL; the shared module only
/// runs these statements and turns their rows into the Schema model.
/// </summary>
/// <param name="ListTables">Lists tables and views for the connection's scope.</param>
/// <param name="ListDatabases">Lists the databases the connection's account can see.</param>
/// <param name="FindObject">Looks up one table or view by name, returning no row when absent.</param>
/// <param name="ReadColumns">Reads one row per column, in declaration order.</param>
/// <param name="ReadPrimaryKey">
/// Reads the primary key's columns, in key order, or <see langword="null"/> when the engine
/// supplies its own combined columns-and-primary-key reader.
/// </param>
/// <param name="ReadForeignKeys">Reads one row per column of every foreign key.</param>
/// <param name="ReadIndexes">Reads one row per column of every index except the primary key's.</param>
internal sealed record IntrospectionSql(
    string ListTables,
    string ListDatabases,
    string FindObject,
    string ReadColumns,
    string? ReadPrimaryKey,
    string ReadForeignKeys,
    string ReadIndexes);
