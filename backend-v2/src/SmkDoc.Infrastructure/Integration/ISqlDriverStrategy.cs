using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Infrastructure.Integration;

public sealed record SqlQueryExecutionInput
{
    public required string PlainConnectionString { get; init; }

    public required ValidatedEndpoint Endpoint { get; init; }

    public required string Sql { get; init; }

    public required IReadOnlyDictionary<string, object?> Parameters { get; init; }

    public required int MaxRows { get; init; }
}

public interface ISqlDriverStrategy
{
    DatabaseProvider Provider { get; }

    (string Host, int Port) ExtractHostAndPort(string plainConnectionString);

    Task<ConnectivityCheckDto> TestConnectivityAsync(
        string plainConnectionString,
        ValidatedEndpoint endpoint,
        CancellationToken ct);

    Task<DatasetExecutionResult> ExecuteReadOnlyAsync(SqlQueryExecutionInput input, CancellationToken ct);
}
