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

    public DateTimeOffset LockedUntil { get; set; }

    public string? ResponseJson { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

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
