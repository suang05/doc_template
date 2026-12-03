namespace SmkDoc.Application.Features.Integration.Abstractions;

public sealed record DatasetExecutionRequest
{
    public required Guid TenantId { get; init; }

    public required Guid DatasetId { get; init; }

    public required IReadOnlyDictionary<string, object?> Parameters { get; init; }
}
