using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Application.Features.Tenancy.ListAuditLogs;

namespace SmkDoc.Api.Controllers.Tenancy;

[ApiController]
[Route("api/v1")]
public sealed class AuditLogsController(ISender sender) : ControllerBase
{
    /// <summary>Lists Control-Plane and cross-tenant audit logs using keyset cursor pagination.</summary>
    [HttpGet("management/audit-logs", Name = "Tenancy_ListManagementAuditLogs")]
    [Authorize(Policy = AuthorizationPolicies.RequireSuperAdmin)]
    [ProducesResponseType<CursorPagedApiResponse<AuditLogDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListManagementAuditLogs(
        [FromQuery] Guid? tenantId = null,
        [FromQuery] string? cursor = null,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ListManagementAuditLogsQuery(tenantId, cursor, limit), ct);
        return Ok(CursorPagedApiResponse<AuditLogDto>.From(result));
    }

    /// <summary>Lists immutable audit logs scoped strictly to the active Data-Plane tenant.</summary>
    [HttpGet("audit-logs", Name = "Tenancy_ListTenantAuditLogs")]
    [Authorize(Policy = AuthorizationPolicies.RequireTenantAdmin)]
    [ProducesResponseType<CursorPagedApiResponse<AuditLogDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListTenantAuditLogs(
        [FromQuery] string? cursor = null,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ListTenantAuditLogsQuery(cursor, limit), ct);
        return Ok(CursorPagedApiResponse<AuditLogDto>.From(result));
    }
}
