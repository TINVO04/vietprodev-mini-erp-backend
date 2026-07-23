using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Suppliers.Dtos;

namespace VietProDev.MiniERP.Api.Features.Suppliers;

[ApiController]
[Route("api/suppliers")]
public sealed class SuppliersController(ISupplierService supplierService) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<SupplierResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<SupplierResponse>>> Create(
        [FromBody] CreateSupplierRequest request,
        CancellationToken cancellationToken)
    {
        var supplier = await supplierService.CreateAsync(request, cancellationToken);
        var response = ApiResponse<SupplierResponse>.SuccessResult(
            supplier,
            "Supplier created successfully.");

        return CreatedAtAction(nameof(GetById), new { id = supplier.Id }, response);
    }

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<SupplierResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SupplierResponse>>>> GetAll(
        CancellationToken cancellationToken)
    {
        var suppliers = await supplierService.GetAllAsync(cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<SupplierResponse>>.SuccessResult(
            suppliers,
            "Suppliers retrieved successfully."));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<SupplierResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<SupplierResponse>>> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var supplier = await supplierService.GetByIdAsync(id, cancellationToken);

        return Ok(ApiResponse<SupplierResponse>.SuccessResult(
            supplier,
            "Supplier retrieved successfully."));
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<SupplierResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<SupplierResponse>>> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateSupplierRequest request,
        CancellationToken cancellationToken)
    {
        var supplier = await supplierService.UpdateAsync(id, request, cancellationToken);

        return Ok(ApiResponse<SupplierResponse>.SuccessResult(
            supplier,
            "Supplier updated successfully."));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<Guid>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<Guid>>> Delete(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        await supplierService.DeleteAsync(id, cancellationToken);

        return Ok(ApiResponse<Guid>.SuccessResult(
            id,
            "Supplier deactivated successfully."));
    }
}
