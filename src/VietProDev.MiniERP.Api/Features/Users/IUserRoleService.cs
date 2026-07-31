using VietProDev.MiniERP.Api.Features.Users.Dtos;

namespace VietProDev.MiniERP.Api.Features.Users;

public interface IUserRoleService
{
    Task<UserRoleResponse> AssignRoleAsync(
        Guid userId,
        AssignRoleRequest request,
        CancellationToken cancellationToken = default);
}
