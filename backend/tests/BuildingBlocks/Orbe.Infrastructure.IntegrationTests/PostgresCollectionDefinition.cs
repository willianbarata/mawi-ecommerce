using Orbe.Testing;

namespace Orbe.Infrastructure.IntegrationTests;

[CollectionDefinition(PostgresCollection.Name)]
public sealed class PostgresCollectionDefinition : ICollectionFixture<PostgresFixture>
{
}
