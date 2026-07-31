using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Roles.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Roles;

public sealed class RoleApiTests
{
    [Fact]
    public async Task GetAll_WithoutToken_ReturnsUnifiedUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/roles");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
    }

    [Fact]
    public async Task GetAll_NonAdminRole_ReturnsUnifiedForbidden()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Manager);

        var response = await client.GetAsync("/api/roles");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
    }

    [Fact]
    public async Task GetAll_AdminRole_ReturnsCanonicalRolesInStableOrder()
    {
        await using var factory = new MiniErpApiFactory();
        await SeedRolesAsync(factory);
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.GetAsync("/api/roles");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<RoleResponse>>>();
        var roles = Assert.IsAssignableFrom<IReadOnlyList<RoleResponse>>(body?.Data);
        Assert.True(body!.Success);
        Assert.Equal(
            SystemRoles.All.OrderBy(role => role),
            roles.Select(role => role.Name));
        Assert.DoesNotContain(roles, role => role.Name == "LEGACY");
    }

    private static async Task SeedRolesAsync(MiniErpApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        dbContext.Roles.AddRange(SystemRoles.All.Select((name, index) => new Role
        {
            Id = Guid.Parse($"10000000-0000-0000-0000-{index + 1:D12}"),
            Name = name,
            Description = name
        }));
        dbContext.Roles.Add(new Role
        {
            Id = Guid.NewGuid(),
            Name = "LEGACY",
            Description = "Legacy"
        });

        await dbContext.SaveChangesAsync();
    }
}
