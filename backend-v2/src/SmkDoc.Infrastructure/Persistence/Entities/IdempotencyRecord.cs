using SmkDoc.Domain.Common;

namespace SmkDoc.Infrastructure.Persistence.Entities;

public sealed class IdempotencyRecord : IMustHaveTenant
{
    private IdempotencyRecord()
    {
    }

    public Guid Id { get; private init; }

    public TenantId TenantId { get; private init; }

    public string CredentialId { get; private init; } = string.Empty;

    public string IdempotencyKey { get; private init; } = string.Empty;

    public string PayloadFingerprint { get; private init; } = string.Empty;

    public string Status { get; private set; } = "in_progress";

    public DateTimeOffset LockedUntil { get; private init; }

    public string? ResponseJson { get; private set; }

    public DateTimeOffset CreatedAt { get; private init; }

    public DateTimeOffset ExpiresAt { get; private init; }

    public static IdempotencyRecord CreateInProgress(
        TenantId tenantId,
        string credentialId,
        string idempotencyKey,
        string payloadFingerprint,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            CredentialId = credentialId,
            IdempotencyKey = idempotencyKey,
            PayloadFingerprint = payloadFingerprint,
            Status = "in_progress",
            LockedUntil = now.AddSeconds(60),
            CreatedAt = now,
            ExpiresAt = now.AddHours(24),
        };

    public static IdempotencyRecord CreateCompletionStub(Guid id, TenantId tenantId) =>
        new()
        {
            Id = id,
            TenantId = tenantId,
        };

    public void MarkCompleted(string responseJson)
    {
        Status = "completed";
        ResponseJson = responseJson;
    }
}
