namespace SmkDoc.Application.Common.Interfaces;

public sealed record EmailMessage
{
    public required string ToAddress { get; init; }

    public required string Subject { get; init; }

    public required string HtmlBody { get; init; }

    public string? AttachmentFileName { get; init; }

    public Stream? AttachmentStream { get; init; }
}
