using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Units.Dtos;

namespace VietProDev.MiniERP.Api.Features.Units;

[ApiController]
[Authorize]
[Route("api/units")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public sealed class UnitsController(IUnitService unitService) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.MasterDataWrite)]
    [ProducesResponseType(typeof(ApiResponse<UnitResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<UnitResponse>>> Create(
        [FromBody] CreateUnitRequest request,
        CancellationToken cancellationToken)
    {
        var unit = await unitService.CreateAsync(request, cancellationToken);
        var response = ApiResponse<UnitResponse>.SuccessResult(
            unit,
            "Unit created successfully.");

        return CreatedAtAction(nameof(GetById), new { id = unit.Id }, response);
    }

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.MasterDataRead)]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<UnitResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<UnitResponse>>>> GetAll(
        CancellationToken cancellationToken)
    {
        var units = await unitService.GetAllAsync(cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<UnitResponse>>.SuccessResult(
            units,
            "Units retrieved successfully."));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.MasterDataRead)]
    [ProducesResponseType(typeof(ApiResponse<UnitResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<UnitResponse>>> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var unit = await unitService.GetByIdAsync(id, cancellationToken);

        return Ok(ApiResponse<UnitResponse>.SuccessResult(
            unit,
            "Unit retrieved successfully."));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.MasterDataWrite)]
    [ProducesResponseType(typeof(ApiResponse<UnitResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<UnitResponse>>> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateUnitRequest request,
        CancellationToken cancellationToken)
    {
        var unit = await unitService.UpdateAsync(id, request, cancellationToken);

        return Ok(ApiResponse<UnitResponse>.SuccessResult(
            unit,
            "Unit updated successfully."));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.MasterDataWrite)]
    [ProducesResponseType(typeof(ApiResponse<Guid>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<Guid>>> Delete(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        await unitService.DeleteAsync(id, cancellationToken);

        return Ok(ApiResponse<Guid>.SuccessResult(
            id,
            "Unit deactivated successfully."));
    }
}
