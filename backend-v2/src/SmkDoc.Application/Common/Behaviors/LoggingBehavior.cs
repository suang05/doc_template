using MediatR;
using Microsoft.Extensions.Logging;

namespace SmkDoc.Application.Common.Behaviors;

public sealed class LoggingBehavior<TRequest, TResponse>(
    ILogger<LoggingBehavior<TRequest, TResponse>> logger,
    TimeProvider timeProvider)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var start = timeProvider.GetTimestamp();
        var response = await next();
        var elapsedMs = (long)timeProvider.GetElapsedTime(start).TotalMilliseconds;
        PipelineLogMessages.LogRequestCompleted(logger, typeof(TRequest).Name, elapsedMs);
        return response;
    }
}
