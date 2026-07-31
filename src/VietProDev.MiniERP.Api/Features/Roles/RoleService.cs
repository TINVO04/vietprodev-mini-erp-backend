using Microsoft.EntityFrameworkCore;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Features.Roles.Dtos;

namespace VietProDev.MiniERP.Api.Features.Roles;

public sealed class RoleService(AppDbContext dbContext) : IRoleService
{
    public async Task<IReadOnlyList<RoleResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Roles
            .AsNoTracking()
            .Where(role => SystemRoles.All.Contains(role.Name))
            .OrderBy(role => role.Name)
            .ThenBy(role => role.Id)
            .Select(role => new RoleResponse(
                role.Id,
                role.Name,
                role.Description))
            .ToListAsync(cancellationToken);
    }
}
