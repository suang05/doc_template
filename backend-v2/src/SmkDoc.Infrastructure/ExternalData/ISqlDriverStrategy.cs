using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Integration;
using SmkDoc.Infrastructure.Security;

namespace SmkDoc.Infrastructure.ExternalData;

public interface ISqlDriverStrategy
{
    DatabaseProvider Provider { get; }

    (string Host, int Port) ExtractHostAndPort(string plainConnectionString);

    Task<ConnectivityCheckDto> TestConnectivityAsync(
        string plainConnectionString,
        ValidatedEndpoint endpoint,
        CancellationToken ct);

    Task<DatasetExecutionResult> ExecuteReadOnlyAsync(
        SqlQueryExecutionInput input,
        CancellationToken ct);
}
