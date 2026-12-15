using SharpDb.Provider.Contract;

namespace SharpDb.Provider.Sqlite.Tests;

/// <summary>
/// The shared schema contract, asserted against a real SQLite database.
/// </summary>
/// <remarks>
/// The body is empty on purpose: every assertion lives in
/// <see cref="SharedSchemaContractSuite"/>, which the MySQL, MariaDB and PostgreSQL projects run
/// against the same schema too. The suite holds only what those four engines answer identically,
/// so running it once per engine is what keeps a shared expectation in one place.
/// </remarks>
/// <param name="database">The seeded database the collection shares.</param>
[Collection(SqliteContractCollection.Name)]
public sealed class SqliteSharedSchemaTests(SqliteContractDatabase database)
    : SharedSchemaContractSuite(database);
