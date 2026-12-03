namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public sealed record TenantWebhookTarget
{
    public required Uri CallbackUrl { get; init; }

    public required string EncryptedHmacSecret { get; init; }

    public required IReadOnlyList<string> AllowedEgressCidrs { get; init; }
}
