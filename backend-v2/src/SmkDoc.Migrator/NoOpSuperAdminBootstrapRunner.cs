using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace SmkDoc.Migrator;

[ExcludeFromCodeCoverage]
internal sealed partial class NoOpSuperAdminBootstrapRunner(ILogger<NoOpSuperAdminBootstrapRunner> logger)
    : ISuperAdminBootstrapRunner
{
    public Task SeedIfEmptyAsync(CancellationToken ct)
    {
        LogBootstrapDeferred(logger);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "SuperAdmin bootstrap deferred until Identity schema (Phase 3).")]
    private static partial void LogBootstrapDeferred(ILogger logger);
}
