using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Tenancy.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record WebhookConfigDto
{
    public required string CallbackUrl { get; init; }

    public bool IsEnabled { get; init; }

    public bool HasSecretConfigured { get; init; }
}
