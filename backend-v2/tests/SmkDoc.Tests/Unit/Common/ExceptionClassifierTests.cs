using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class ExceptionClassifierTests
{
    [Fact]
    public void Classify_SecurityViolationException_CoarsensDetailAndReturns403Terminal()
    {
        var result = ExceptionClassifier.Classify(
            SecurityViolationException.EgressDenied("169.254.169.254 metadata blocked"));

        Assert.Equal(403, result.StatusCode);
        Assert.Equal(ErrorCodes.EgressDenied, result.ErrorCode);
        Assert.Equal(WorkerRetryPolicy.Terminal, result.RetryPolicy);
        Assert.DoesNotContain("169.254.169.254", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Classify_IdempotencyInProgressConflict_Returns409WithRetryAfterTwoSeconds()
    {
        var result = ExceptionClassifier.Classify(ConflictException.IdempotencyInProgress("key-1"));

        Assert.Equal(409, result.StatusCode);
        Assert.Equal(ErrorCodes.IdempotencyInProgress, result.ErrorCode);
        Assert.Equal(2, result.RetryAfterSeconds);
        Assert.Equal(WorkerRetryPolicy.Terminal, result.RetryPolicy);
    }

    [Fact]
    public void Classify_ExternalServiceAndTimeout_ReturnTransientRetryPolicy()
    {
        var unavailable = ExceptionClassifier.Classify(ExternalServiceException.Unavailable("Gotenberg"));
        var timeout = ExceptionClassifier.Classify(new TimeoutException("timed out"));

        Assert.Equal(503, unavailable.StatusCode);
        Assert.Equal(WorkerRetryPolicy.Transient, unavailable.RetryPolicy);
        Assert.Equal(504, timeout.StatusCode);
        Assert.Equal(WorkerRetryPolicy.Transient, timeout.RetryPolicy);
    }

    [Fact]
    public void Classify_UnhandledException_CoarsensDetailAndReturns500()
    {
        var result = ExceptionClassifier.Classify(new InvalidOperationException("internal secret stack"));

        Assert.Equal(500, result.StatusCode);
        Assert.Equal(ErrorCodes.InternalError, result.ErrorCode);
        Assert.Equal("An unexpected error occurred.", result.Detail);
    }
}
