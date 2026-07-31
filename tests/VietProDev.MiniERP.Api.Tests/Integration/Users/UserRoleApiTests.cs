using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Users.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Users;

public sealed class UserRoleApiTests
{
    [Fact]
    public async Task AssignRole_WithoutToken_ReturnsUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            $"/api/users/{Guid.NewGuid()}/roles",
            new AssignRoleRequest(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AssignRole_NonAdminRole_ReturnsForbidden()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Manager);

        var response = await client.PostAsJsonAsync(
            $"/api/users/{Guid.NewGuid()}/roles",
            new AssignRoleRequest(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AssignRole_AdminRole_CreatesIdempotentAssignment()
    {
        await using var factory = new MiniErpApiFactory();
        var (user, role) = await SeedAsync(factory);
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var firstResponse = await client.PostAsJsonAsync(
            $"/api/users/{user.Id}/roles",
            new AssignRoleRequest(role.Id));
        var secondResponse = await client.PostAsJsonAsync(
            $"/api/users/{user.Id}/roles",
            new AssignRoleRequest(role.Id));

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var firstBody = await firstResponse.Content
            .ReadFromJsonAsync<ApiResponse<UserRoleResponse>>();
        var secondBody = await secondResponse.Content
            .ReadFromJsonAsync<ApiResponse<UserRoleResponse>>();
        Assert.Equal(firstBody?.Data, secondBody?.Data);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(
            1,
            await dbContext.UserRoles.CountAsync(
                assignment => assignment.UserId == user.Id && assignment.RoleId == role.Id));
    }

    [Fact]
    public async Task AssignRole_EmptyRoleId_ReturnsBadRequest()
    {
        await using var factory = new MiniErpApiFactory();
        var (user, _) = await SeedAsync(factory);
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.PostAsJsonAsync(
            $"/api/users/{user.Id}/roles",
            new AssignRoleRequest(Guid.Empty));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.Contains(nameof(AssignRoleRequest.RoleId), body!.Errors!.Keys);
    }

    [Fact]
    public async Task AssignRole_MissingUser_ReturnsNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        var (_, role) = await SeedAsync(factory);
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.PostAsJsonAsync(
            $"/api/users/{Guid.NewGuid()}/roles",
            new AssignRoleRequest(role.Id));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<(User User, Role Role)> SeedAsync(MiniErpApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = $"assign-role-{Guid.NewGuid():N}@example.com",
            PasswordHash = "HASH",
            IsActive = true,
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
