using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.Abstractions;

public interface IDataConnectionTester
{
    string ValidateAndEncrypt(DatabaseProvider provider, string plainConnectionString);

    Task<ConnectivityCheckDto> TestConnectivityAsync(
        Guid tenantId,
        DatabaseProvider provider,
        string plainConnectionString,
        CancellationToken ct);
}
