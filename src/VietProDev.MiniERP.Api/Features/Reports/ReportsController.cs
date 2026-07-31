using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Reports.Dtos;

namespace VietProDev.MiniERP.Api.Features.Reports;

[ApiController]
[Authorize]
[Route("api/reports")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public sealed class ReportsController(IReportService reportService) : ControllerBase
{
    [HttpGet("revenue")]
    [Authorize(Policy = AuthorizationPolicies.ReportRead)]
    [ProducesResponseType(typeof(ApiResponse<RevenueReportResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<RevenueReportResponse>>> GetRevenue(
        [FromQuery] RevenueReportQuery query,
        CancellationToken cancellationToken)
    {
        var report = await reportService.GetRevenueAsync(query, cancellationToken);

        return Ok(ApiResponse<RevenueReportResponse>.SuccessResult(
            report,
            "Revenue report retrieved successfully."));
    }

    [HttpGet("inventory-low-stock")]
    [Authorize(Policy = AuthorizationPolicies.ReportRead)]
    [ProducesResponseType(
        typeof(ApiResponse<IReadOnlyList<LowStockProductResponse>>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LowStockProductResponse>>>>
        GetLowStock(CancellationToken cancellationToken)
    {
        var report = await reportService.GetLowStockAsync(cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<LowStockProductResponse>>.SuccessResult(
            report,
            "Low-stock inventory report retrieved successfully."));
    }

    [HttpGet("sales/export")]
    [Authorize(Policy = AuthorizationPolicies.ReportRead)]
    [Produces("text/csv")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportSales(CancellationToken cancellationToken)
    {
        var export = await reportService.ExportSalesAsync(cancellationToken);

        return File(export.Content, export.ContentType, export.FileName);
    }
}
