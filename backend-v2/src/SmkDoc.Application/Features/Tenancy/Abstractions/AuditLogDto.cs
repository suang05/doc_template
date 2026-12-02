using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Tenancy.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record AuditLogDto
{
    public required Guid Id { get; init; }

    public Guid? TenantId { get; init; }

    public Guid? ActorId { get; init; }

    public required string ActorType { get; init; }

    public required string CallerIdentity { get; init; }

    public required string Action { get; init; }

    public required string ResourceType { get; init; }

    public required string ResourceId { get; init; }

    public string? TraceId { get; init; }

    public string? MetadataJson { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
