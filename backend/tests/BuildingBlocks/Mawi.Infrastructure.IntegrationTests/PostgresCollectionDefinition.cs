using Mawi.Testing;

namespace Mawi.Infrastructure.IntegrationTests;

[CollectionDefinition(PostgresCollection.Name)]
public sealed class PostgresCollectionDefinition : ICollectionFixture<PostgresFixture>
{
}
