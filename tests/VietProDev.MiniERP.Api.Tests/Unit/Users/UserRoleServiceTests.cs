using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Users;
using VietProDev.MiniERP.Api.Features.Users.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class UserRoleServiceTests
{
    [Fact]
    public async Task AssignRoleAsync_ValidRequest_CreatesAssignment()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (user, role) = await SeedAsync(dbContext);
        var service = CreateService(dbContext);

        var result = await service.AssignRoleAsync(
            user.Id,
            new AssignRoleRequest(role.Id));

        Assert.Equal(user.Id, result.UserId);
        Assert.Equal(role.Id, result.RoleId);
        Assert.Equal(SystemRoles.Staff, result.RoleName);
        Assert.Single(await dbContext.UserRoles.ToListAsync());
    }

    [Fact]
    public async Task AssignRoleAsync_DuplicateRequest_IsIdempotent()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (user, role) = await SeedAsync(dbContext);
        var service = CreateService(dbContext);

        var first = await service.AssignRoleAsync(user.Id, new AssignRoleRequest(role.Id));
        var second = await service.AssignRoleAsync(user.Id, new AssignRoleRequest(role.Id));

        Assert.Equal(first, second);
        Assert.Single(await dbContext.UserRoles.ToListAsync());
    }

    [Fact]
    public async Task AssignRoleAsync_InactiveUser_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (user, role) = await SeedAsync(dbContext, isActive: false);
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.AssignRoleAsync(user.Id, new AssignRoleRequest(role.Id)));

        Assert.Equal("Role cannot be assigned to an inactive user.", exception.Message);
        Assert.Empty(await dbContext.UserRoles.ToListAsync());
    }

    [Fact]
    public async Task AssignRoleAsync_NonCanonicalRole_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (user, _) = await SeedAsync(dbContext);
        var legacyRole = new Role
        {
            Id = Guid.NewGuid(),
            Name = "LEGACY"
        };
        dbContext.Roles.Add(legacyRole);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.AssignRoleAsync(user.Id, new AssignRoleRequest(legacyRole.Id)));

        Assert.Equal("Only canonical system roles can be assigned.", exception.Message);
    }

    [Fact]
    public async Task AssignRoleAsync_MissingUser_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (_, role) = await SeedAsync(dbContext);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.AssignRoleAsync(Guid.NewGuid(), new AssignRoleRequest(role.Id)));
    }

    private static UserRoleService CreateService(Data.AppDbContext dbContext) =>
        new(dbContext, NullLogger<UserRoleService>.Instance);

    private static async Task<(User User, Role Role)> SeedAsync(
        Data.AppDbContext dbContext,
        bool isActive = true)
    {
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = $"user-{Guid.NewGuid():N}@example.com",
            PasswordHash = "HASH",
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var role = new Role
        {
            Id = Guid.NewGuid(),
            Name = SystemRoles.Staff,
            Description = "Staff"
        };

        dbContext.AddRange(user, role);
        await dbContext.SaveChangesAsync();

        return (user, role);
    }
}
