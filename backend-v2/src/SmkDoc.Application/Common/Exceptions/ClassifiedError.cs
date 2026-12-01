namespace SmkDoc.Application.Common.Exceptions;

public sealed record ClassifiedError
{
    public required int StatusCode { get; init; }

    public required string ErrorCode { get; init; }

    public required string Title { get; init; }

    public required string Detail { get; init; }

    public required WorkerRetryPolicy RetryPolicy { get; init; }

    public int? RetryAfterSeconds { get; init; }

    public bool RequireWwwAuthenticate { get; init; }

    public IReadOnlyList<ErrorDetailItem>? Errors { get; init; }
}
