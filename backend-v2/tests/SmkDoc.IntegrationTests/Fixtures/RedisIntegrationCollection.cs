using Xunit;

namespace SmkDoc.IntegrationTests.Fixtures;

[CollectionDefinition("RedisIntegration")]
public sealed class RedisIntegrationCollection : ICollectionFixture<RedisIntegrationFixture>;
