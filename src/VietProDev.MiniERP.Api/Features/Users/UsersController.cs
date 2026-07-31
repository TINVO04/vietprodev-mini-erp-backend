using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Users.Dtos;

namespace VietProDev.MiniERP.Api.Features.Users;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
[Route("api/users")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public sealed class UsersController(IUserRoleService userRoleService) : ControllerBase
{
    [HttpPost("{id:guid}/roles")]
    [ProducesResponseType(typeof(ApiResponse<UserRoleResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<UserRoleResponse>>> AssignRole(
        [FromRoute] Guid id,
        [FromBody] AssignRoleRequest request,
        CancellationToken cancellationToken)
    {
        var assignment = await userRoleService.AssignRoleAsync(id, request, cancellationToken);

        return Ok(ApiResponse<UserRoleResponse>.SuccessResult(
            assignment,
            "Role assigned successfully."));
    }
}
