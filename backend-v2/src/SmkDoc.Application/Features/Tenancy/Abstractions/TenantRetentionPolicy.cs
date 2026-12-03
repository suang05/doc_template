namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public sealed record TenantRetentionPolicy(Guid TenantId, int RetentionDays);
