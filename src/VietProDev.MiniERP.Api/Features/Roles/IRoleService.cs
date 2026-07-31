using VietProDev.MiniERP.Api.Features.Roles.Dtos;

namespace VietProDev.MiniERP.Api.Features.Roles;

public interface IRoleService
{
    Task<IReadOnlyList<RoleResponse>> GetAllAsync(
        CancellationToken cancellationToken = default);
}
