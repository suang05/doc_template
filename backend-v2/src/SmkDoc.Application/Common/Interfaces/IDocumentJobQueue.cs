using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Common.Interfaces;

public interface IDocumentJobQueue
{
    Task EnqueueAsync(Guid jobId, Guid tenantId, CancellationToken ct);

    Task<ClaimedJob?> TryClaimNextAsync(string workerId, TimeSpan leaseDuration, CancellationToken ct);
}
