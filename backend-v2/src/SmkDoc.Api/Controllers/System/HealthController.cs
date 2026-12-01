using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Common;

namespace SmkDoc.Api.Controllers.System;

[ApiController]
[Route("health")]
[AllowAnonymous]
public sealed class HealthController : ControllerBase
{
    /// <summary>Liveness probe indicating the API process is responsive.</summary>
    [HttpGet("live", Name = "System_HealthLive")]
    [ProducesResponseType<ApiResponse<HealthLiveResponse>>(StatusCodes.Status200OK)]
    public IActionResult Live() => Ok(new ApiResponse<HealthLiveResponse>(new HealthLiveResponse("Healthy")));
}
