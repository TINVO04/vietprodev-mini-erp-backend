using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Health;

namespace VietProDev.MiniERP.Api.Features.Health;

[ApiController]
[Route("api/health")]
public sealed class HealthController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<HealthResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResponse<HealthResponse>> Get()
    {
        var health = new HealthResponse(
            Status: "Healthy",
            Service: "VietProDev Mini ERP API",
            TimestampUtc: DateTimeOffset.UtcNow);

        return Ok(ApiResponse<HealthResponse>.SuccessResult(
            health,
            "Service is healthy"));
    }
}
