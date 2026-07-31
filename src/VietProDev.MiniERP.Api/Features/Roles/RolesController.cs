using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Roles.Dtos;

namespace VietProDev.MiniERP.Api.Features.Roles;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
[Route("api/roles")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public sealed class RolesController(IRoleService roleService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(
        typeof(ApiResponse<IReadOnlyList<RoleResponse>>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RoleResponse>>>> GetAll(
        CancellationToken cancellationToken)
    {
        var roles = await roleService.GetAllAsync(cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<RoleResponse>>.SuccessResult(
            roles,
            "Roles retrieved successfully."));
    }
}
