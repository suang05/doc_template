using Xunit;

namespace SmkDoc.IntegrationTests.Fixtures;

[CollectionDefinition("PostgresIntegration")]
public sealed class PostgresIntegrationCollection : ICollectionFixture<PostgresIntegrationFixture>;
