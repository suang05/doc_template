using Microsoft.Extensions.Logging;

namespace SmkDoc.Infrastructure.Security;

internal static partial class SecurityLogEvents
{
    [LoggerMessage(
        EventId = 4101,
        Level = LogLevel.Warning,
        Message = "SSRF egress denied for tenant {TenantId} targeting host {Host}:{Port} (reason: {Reason}).")]
    public static partial void EgressDenied(
        ILogger logger,
        Guid tenantId,
        string host,
        int port,
        string reason);

    [LoggerMessage(
        EventId = 4102,
        Level = LogLevel.Warning,
        Message = "Template upload rejected by security scanner for file {FileName} (reason: {Reason}).")]
    public static partial void TemplateSecurityRejected(
        ILogger logger,
        string fileName,
        string reason);
}
