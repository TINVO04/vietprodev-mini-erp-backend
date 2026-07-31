using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Inventory.Dtos;

namespace VietProDev.MiniERP.Api.Features.Inventory;

[ApiController]
[Authorize]
[Route("api/inventory")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public sealed class InventoryController(IInventoryService inventoryService) : ControllerBase
{
    [HttpPost("import")]
    [Authorize(Policy = AuthorizationPolicies.InventoryWrite)]
    [ProducesResponseType(typeof(ApiResponse<InventoryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<InventoryResponse>>> Import(
        [FromBody] InventoryMovementRequest request,
        CancellationToken cancellationToken)
    {
        var inventory = await inventoryService.ImportAsync(request, cancellationToken);

        return Ok(ApiResponse<InventoryResponse>.SuccessResult(
            inventory,
            "Inventory imported successfully."));
    }

    [HttpPost("export")]
    [Authorize(Policy = AuthorizationPolicies.InventoryWrite)]
    [ProducesResponseType(typeof(ApiResponse<InventoryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<InventoryResponse>>> Export(
        [FromBody] InventoryMovementRequest request,
        CancellationToken cancellationToken)
    {
        var inventory = await inventoryService.ExportAsync(request, cancellationToken);

        return Ok(ApiResponse<InventoryResponse>.SuccessResult(
            inventory,
            "Inventory exported successfully."));
    }

    [HttpGet("products/{productId:guid}")]
    [Authorize(Policy = AuthorizationPolicies.InventoryRead)]
    [ProducesResponseType(typeof(ApiResponse<InventoryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<InventoryResponse>>> GetByProductId(
        [FromRoute] Guid productId,
        CancellationToken cancellationToken)
    {
        var inventory = await inventoryService.GetByProductIdAsync(productId, cancellationToken);

        return Ok(ApiResponse<InventoryResponse>.SuccessResult(
            inventory,
            "Inventory retrieved successfully."));
    }

    [HttpGet("transactions")]
    [Authorize(Policy = AuthorizationPolicies.InventoryRead)]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<StockTransactionResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<StockTransactionResponse>>>> GetTransactions(
        CancellationToken cancellationToken)
    {
        var transactions = await inventoryService.GetTransactionsAsync(cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<StockTransactionResponse>>.SuccessResult(
            transactions,
            "Inventory transactions retrieved successfully."));
    }
}
