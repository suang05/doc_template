using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Contracts.Tenancy;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Application.Features.Tenancy.ActivateTenant;
using SmkDoc.Application.Features.Tenancy.CreateTenant;
using SmkDoc.Application.Features.Tenancy.GetTenantById;
using SmkDoc.Application.Features.Tenancy.ListTenants;
using SmkDoc.Application.Features.Tenancy.SuspendTenant;
using SmkDoc.Application.Features.Tenancy.UpdateTenant;
using SmkDoc.Application.Features.Tenancy.UpdateTenantQuota;

namespace SmkDoc.Api.Controllers.Tenancy;

[ApiController]
[Route("api/v1/management/tenants")]
[Authorize(Policy = AuthorizationPolicies.RequireSuperAdmin)]
public sealed class ManagementTenantsController(ISender sender) : ControllerBase
{
    /// <summary>Lists tenants with offset pagination, search, and allow-listed sorting.</summary>
    [HttpGet(Name = "Tenancy_ListTenants")]
    [ProducesResponseType<PagedApiResponse<TenantSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? sort = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ListTenantsQuery(page, pageSize, search, sort), ct);
        return Ok(PagedApiResponse<TenantSummaryDto>.From(result));
    }

    /// <summary>Creates a new tenant on the platform Control Plane.</summary>
    [HttpPost(Name = "Tenancy_CreateTenant")]
    [ProducesResponseType<ApiResponse<TenantDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateTenantRequest request, CancellationToken ct)
    {
        var dto = await sender.Send(
            new CreateTenantCommand
            {
                Slug = request.Slug,
                Name = request.Name,
                Quota = request.Quota is null ? null : MapQuota(request.Quota),
            },
            ct);
        return Created(new Uri($"/api/v1/management/tenants/{dto.Id}", UriKind.Relative), new ApiResponse<TenantDto>(dto));
    }

    /// <summary>Retrieves full configuration and quota details for a single tenant.</summary>
    [HttpGet("{id:guid}", Name = "Tenancy_GetTenantById")]
    [ProducesResponseType<ApiResponse<TenantDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new GetTenantByIdQuery(id), ct);
        return Ok(new ApiResponse<TenantDto>(dto));
    }

    /// <summary>Updates tenant display name, webhook settings, and allowed egress CIDRs.</summary>
    [HttpPut("{id:guid}", Name = "Tenancy_UpdateTenant")]
    [ProducesResponseType<ApiResponse<TenantDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateTenantRequest request, CancellationToken ct)
    {
        var dto = await sender.Send(
            new UpdateTenantCommand
            {
                TenantId = id,
                Name = request.Name,
                WebhookCallbackUrl = request.WebhookCallbackUrl,
                WebhookHmacSecret = request.WebhookHmacSecret,
                WebhookEnabled = request.WebhookEnabled,
                ClearWebhook = request.ClearWebhook ?? false,
                AllowedEgressCidrs = request.AllowedEgressCidrs,
            },
            ct);
        return Ok(new ApiResponse<TenantDto>(dto));
    }

    /// <summary>Updates operational quota limits for a tenant.</summary>
    [HttpPut("{id:guid}/quotas", Name = "Tenancy_UpdateTenantQuota")]
    [ProducesResponseType<ApiResponse<TenantDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateQuota(Guid id, [FromBody] TenantQuotaRequest request, CancellationToken ct)
    {
        var dto = await sender.Send(new UpdateTenantQuotaCommand(id, MapQuota(request)), ct);
        return Ok(new ApiResponse<TenantDto>(dto));
    }

    /// <summary>Suspends a tenant and invalidates its distributed status cache across pods.</summary>
    [HttpPost("{id:guid}:suspend", Name = "Tenancy_SuspendTenant")]
    [ProducesResponseType<ApiResponse<TenantDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Suspend(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new SuspendTenantCommand(id), ct);
        return Ok(new ApiResponse<TenantDto>(dto));
    }

    /// <summary>Reactivates a previously suspended tenant.</summary>
    [HttpPost("{id:guid}:activate", Name = "Tenancy_ActivateTenant")]
    [ProducesResponseType<ApiResponse<TenantDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new ActivateTenantCommand(id), ct);
        return Ok(new ApiResponse<TenantDto>(dto));
    }

    private static TenantQuotaDto MapQuota(TenantQuotaRequest quota) =>
        new()
        {
            MaxTemplatesPerTenant = quota.MaxTemplatesPerTenant,
            MaxDocumentsPerMonth = quota.MaxDocumentsPerMonth,
            MaxBatchItems = quota.MaxBatchItems,
            MaxStorageMb = quota.MaxStorageMb,
            RetentionDays = quota.RetentionDays,
        };
}
