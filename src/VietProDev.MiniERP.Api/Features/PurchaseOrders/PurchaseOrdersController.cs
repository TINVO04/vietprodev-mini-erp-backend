using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.PurchaseOrders;

[ApiController]
[Authorize]
[Route("api/purchase-orders")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public sealed class PurchaseOrdersController(IPurchaseOrderService purchaseOrderService) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.OrderCreate)]
    [ProducesResponseType(typeof(ApiResponse<PurchaseOrderResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<PurchaseOrderResponse>>> Create(
        [FromBody] CreatePurchaseOrderRequest request,
        CancellationToken cancellationToken)
    {
        var purchaseOrder = await purchaseOrderService.CreateAsync(request, cancellationToken);
        var response = ApiResponse<PurchaseOrderResponse>.SuccessResult(
            purchaseOrder,
            "Purchase order created successfully.");

        return CreatedAtAction(nameof(GetById), new { id = purchaseOrder.Id }, response);
    }

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.OrderRead)]
    [ProducesResponseType(
        typeof(ApiResponse<PaginatedResponse<PurchaseOrderResponse>>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<PaginatedResponse<PurchaseOrderResponse>>>> GetAll(
        [FromQuery] PurchaseOrderListQuery query,
        CancellationToken cancellationToken)
    {
        var purchaseOrders = await purchaseOrderService.GetAllAsync(query, cancellationToken);

        return Ok(ApiResponse<PaginatedResponse<PurchaseOrderResponse>>.SuccessResult(
            purchaseOrders,
            "Purchase orders retrieved successfully."));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.OrderRead)]
    [ProducesResponseType(typeof(ApiResponse<PurchaseOrderResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<PurchaseOrderResponse>>> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var purchaseOrder = await purchaseOrderService.GetByIdAsync(id, cancellationToken);

        return Ok(ApiResponse<PurchaseOrderResponse>.SuccessResult(
            purchaseOrder,
            "Purchase order retrieved successfully."));
    }

    [HttpPost("{id:guid}/confirm")]
    [Authorize(Policy = AuthorizationPolicies.OrderApprove)]
    [ProducesResponseType(typeof(ApiResponse<PurchaseOrderResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<PurchaseOrderResponse>>> Confirm(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var purchaseOrder = await purchaseOrderService.ConfirmAsync(id, cancellationToken);

        return Ok(ApiResponse<PurchaseOrderResponse>.SuccessResult(
            purchaseOrder,
            "Purchase order confirmed successfully."));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = AuthorizationPolicies.OrderApprove)]
    [ProducesResponseType(typeof(ApiResponse<PurchaseOrderResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<PurchaseOrderResponse>>> Cancel(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var purchaseOrder = await purchaseOrderService.CancelAsync(id, cancellationToken);

        return Ok(ApiResponse<PurchaseOrderResponse>.SuccessResult(
            purchaseOrder,
            "Purchase order cancelled successfully."));
    }
}
