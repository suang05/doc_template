namespace SmkDoc.Application.Common.Interfaces;

public sealed record WebhookDispatchRequest
{
    public required Uri CallbackUrl { get; init; }

    public required string EventType { get; init; }

    public required string PayloadJson { get; init; }

    public required string HmacSecret { get; init; }

    public required IReadOnlyList<string> AllowedEgressCidrs { get; init; }
}
