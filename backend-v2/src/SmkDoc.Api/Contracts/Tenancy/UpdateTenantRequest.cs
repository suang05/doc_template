using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Tenancy;

[ExcludeFromCodeCoverage]
public sealed record UpdateTenantRequest
{
    public required string Name { get; init; }

    public string? WebhookCallbackUrl { get; init; }

    public string? WebhookHmacSecret { get; init; }

    public bool? WebhookEnabled { get; init; }

    public bool? ClearWebhook { get; init; }

    public IReadOnlyList<string>? AllowedEgressCidrs { get; init; }
}
