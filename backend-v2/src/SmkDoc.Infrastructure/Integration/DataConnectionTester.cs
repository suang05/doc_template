using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Infrastructure.Integration;

public sealed class DataConnectionTester(
    SqlDriverStrategyRegistry strategyRegistry,
    IConnectionHostValidator hostValidator) : IDataConnectionTester
{
    public async Task<ConnectivityCheckDto> TestConnectivityAsync(
        Guid tenantId,
        DatabaseProvider provider,
        string plainConnectionString,
        CancellationToken ct)
    {
        var strategy = strategyRegistry.GetRequired(provider);
        var (host, port) = strategy.ExtractHostAndPort(plainConnectionString);
        var endpoint = await hostValidator.ResolveAndPinAsync(tenantId, host, port, ct);
        return await strategy.TestConnectivityAsync(plainConnectionString, endpoint, ct);
    }
}
