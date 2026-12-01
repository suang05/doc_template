using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace SmkDoc.Application.Common.Behaviors;

[ExcludeFromCodeCoverage]
internal static partial class PipelineLogMessages
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Handled {RequestName} in {ElapsedMs} ms")]
    internal static partial void LogRequestCompleted(ILogger logger, string requestName, long elapsedMs);
}
