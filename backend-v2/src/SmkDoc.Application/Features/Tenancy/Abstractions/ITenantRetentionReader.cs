namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public interface ITenantRetentionReader
{
    Task<IReadOnlyList<TenantRetentionPolicy>> ListActiveRetentionPoliciesAsync(CancellationToken ct);
}
