using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Common.Interfaces;

public interface IOutboxClaimStore
{
    Task<IReadOnlyList<OutboxClaimRecord>> ClaimDueBatchAsync(int batchSize, CancellationToken ct);

    Task MarkProcessedAsync(Guid id, CancellationToken ct);

    Task RecordFailureAsync(Guid id, int currentAttempts, string errorMessage, DateTimeOffset now, CancellationToken ct);
}
