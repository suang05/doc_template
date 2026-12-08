namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IDocumentJobLeaseController
{
    Task RenewLeaseAsync(Guid jobId, string workerId, TimeSpan leaseDuration, CancellationToken ct);

    Task<bool> IsCancelRequestedAsync(Guid jobId, CancellationToken ct);

    Task RequestCancelSignalAsync(Guid jobId, CancellationToken ct);
}
