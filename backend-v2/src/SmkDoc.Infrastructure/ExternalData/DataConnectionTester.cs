using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Integration;
using SmkDoc.Infrastructure.Security;

namespace SmkDoc.Infrastructure.ExternalData;

public sealed class DataConnectionTester(
    SqlDriverStrategyRegistry strategyRegistry,
    IConnectionHostValidator hostValidator,
    ISecretEncryptor secretEncryptor) : IDataConnectionTester
{
    public string ValidateAndEncrypt(DatabaseProvider provider, string plainConnectionString)
    {
        var strategy = strategyRegistry.GetRequired(provider);
        _ = strategy.ExtractHostAndPort(plainConnectionString);
        return secretEncryptor.Encrypt(plainConnectionString);
    }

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
