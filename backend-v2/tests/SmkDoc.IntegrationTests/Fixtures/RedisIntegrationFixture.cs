using System.Globalization;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Xunit;

namespace SmkDoc.IntegrationTests.Fixtures;

public sealed class RedisIntegrationFixture : IAsyncLifetime
{
    private readonly IContainer _container = new ContainerBuilder("redis:7-alpine")
        .WithPortBinding(6379, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted("redis-cli", "ping"))
        .Build();

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var port = _container.GetMappedPublicPort(6379);
        ConnectionString = string.Create(CultureInfo.InvariantCulture, $"{_container.Hostname}:{port}");
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();
}
