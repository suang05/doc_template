using SmkDoc.Application.Common.Models;
using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Interfaces;

public interface IIdempotencyStore
{
    Task<IdempotencyLeaseResult> TryAcquireOrGetAsync(
        TenantId tenantId,
        string credentialId,
        string idempotencyKey,
        string payloadFingerprint,
        CancellationToken ct);

    Task ReleaseInProgressAsync(Guid recordId, CancellationToken ct);
}
