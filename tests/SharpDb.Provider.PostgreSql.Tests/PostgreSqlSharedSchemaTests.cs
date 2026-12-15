using SharpDb.Provider.Contract;

namespace SharpDb.Provider.PostgreSql.Tests;

/// <summary>
/// The shared schema contract, asserted against a real PostgreSQL server.
/// </summary>
/// <remarks>
/// The body is empty on purpose: every assertion lives in
/// <see cref="SharedSchemaContractSuite"/>, which the SQLite, MySQL and MariaDB projects run
/// against the same schema too. The suite holds only what those four engines answer identically,
/// so running it once per engine is what keeps a shared expectation in one place.
/// </remarks>
/// <param name="database">The seeded container the collection shares.</param>
[Collection(PostgreSqlContractCollection.Name)]
public sealed class PostgreSqlSharedSchemaTests(PostgreSqlContractDatabase database)
    : SharedSchemaContractSuite(database);
