using Microsoft.EntityFrameworkCore;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Roles;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class RoleServiceTests
{
    [Fact]
    public async Task GetAllAsync_ReturnsOnlyCanonicalRolesInStableOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        dbContext.Roles.AddRange(
            new Role { Id = Guid.NewGuid(), Name = SystemRoles.Staff, Description = "Staff" },
            new Role { Id = Guid.NewGuid(), Name = SystemRoles.Admin, Description = "Admin" },
            new Role { Id = Guid.NewGuid(), Name = SystemRoles.Manager, Description = "Manager" },
            new Role { Id = Guid.NewGuid(), Name = SystemRoles.Accountant, Description = "Accountant" },
            new Role { Id = Guid.NewGuid(), Name = "LEGACY", Description = "Legacy" });
        await dbContext.SaveChangesAsync();
        var service = new RoleService(dbContext);

        var result = await service.GetAllAsync();

        Assert.Equal(
            SystemRoles.All.OrderBy(role => role),
            result.Select(role => role.Name));
        Assert.DoesNotContain(result, role => role.Name == "LEGACY");
    }
}
