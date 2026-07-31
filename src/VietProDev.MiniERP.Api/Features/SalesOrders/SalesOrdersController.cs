using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.SalesOrders;

[ApiController]
[Authorize]
[Route("api/sales-orders")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public sealed class SalesOrdersController(ISalesOrderService salesOrderService) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.OrderCreate)]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<SalesOrderResponse>>> Create(
        [FromBody] CreateSalesOrderRequest request,
        CancellationToken cancellationToken)
    {
        var salesOrder = await salesOrderService.CreateAsync(request, cancellationToken);
        var response = ApiResponse<SalesOrderResponse>.SuccessResult(
            salesOrder,
            "Sales order created successfully.");

        return CreatedAtAction(nameof(GetById), new { id = salesOrder.Id }, response);
    }

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.OrderRead)]
    [ProducesResponseType(
        typeof(ApiResponse<PaginatedResponse<SalesOrderResponse>>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<PaginatedResponse<SalesOrderResponse>>>> GetAll(
        [FromQuery] SalesOrderListQuery query,
        CancellationToken cancellationToken)
    {
        var salesOrders = await salesOrderService.GetAllAsync(query, cancellationToken);

        return Ok(ApiResponse<PaginatedResponse<SalesOrderResponse>>.SuccessResult(
            salesOrders,
            "Sales orders retrieved successfully."));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.OrderRead)]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<SalesOrderResponse>>> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var salesOrder = await salesOrderService.GetByIdAsync(id, cancellationToken);

        return Ok(ApiResponse<SalesOrderResponse>.SuccessResult(
            salesOrder,
            "Sales order retrieved successfully."));
    }

    [HttpPost("{id:guid}/confirm")]
    [Authorize(Policy = AuthorizationPolicies.OrderApprove)]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<SalesOrderResponse>>> Confirm(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var salesOrder = await salesOrderService.ConfirmAsync(id, cancellationToken);

        return Ok(ApiResponse<SalesOrderResponse>.SuccessResult(
            salesOrder,
            "Sales order confirmed successfully."));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = AuthorizationPolicies.OrderApprove)]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<SalesOrderResponse>>> Cancel(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var salesOrder = await salesOrderService.CancelAsync(id, cancellationToken);

        return Ok(ApiResponse<SalesOrderResponse>.SuccessResult(
            salesOrder,
            "Sales order cancelled successfully."));
    }
}
