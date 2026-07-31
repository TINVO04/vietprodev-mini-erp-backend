using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Jobs.Dtos;

namespace VietProDev.MiniERP.Api.Features.Jobs;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
[Route("api/jobs")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public sealed class JobsController(IDailySummaryJobRunner runner) : ControllerBase
{
    [HttpPost("daily-summary/run")]
    [ProducesResponseType(typeof(ApiResponse<DailySummaryResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<DailySummaryResponse>>> RunDailySummary(
        CancellationToken cancellationToken)
    {
        var summary = await runner.RunAsync(cancellationToken);

        return Ok(ApiResponse<DailySummaryResponse>.SuccessResult(
            summary,
            "Daily summary job completed successfully."));
    }
}
