using System.Net;
using System.Net.Http.Json;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Inventory.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration;

public sealed class InventoryAuthorizationApiTests
{
    [Theory]
    [InlineData("GET", "/api/inventory/transactions")]
    [InlineData("GET", "/api/inventory/products/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/inventory/import")]
    [InlineData("POST", "/api/inventory/export")]
    public async Task InventoryEndpoint_WithoutToken_ReturnsUnifiedUnauthorized(
        string method,
        string url)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        using var request = CreateRequest(method, url);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Equal(
            "Authentication is required or the access token is invalid.",
            body.Message);
    }

    [Theory]
    [InlineData(SystemRoles.Manager, "/api/inventory/import")]
    [InlineData(SystemRoles.Accountant, "/api/inventory/import")]
    [InlineData(SystemRoles.Manager, "/api/inventory/export")]
    [InlineData(SystemRoles.Accountant, "/api/inventory/export")]
    public async Task Write_DisallowedRole_ReturnsUnifiedForbidden(string role, string url)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.PostAsJsonAsync(
            url,
            new InventoryMovementRequest(Guid.NewGuid(), 1, "Authorization test"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Equal("You do not have permission to access this resource.", body.Message);
    }

    [Fact]
    public async Task Read_AccountantRole_ReturnsUnifiedForbidden()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Accountant);

        var response = await client.GetAsync("/api/inventory/transactions");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Staff)]
    public async Task Write_AllowedRole_ReachesBusinessEndpoint(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.PostAsJsonAsync(
            "/api/inventory/import",
            new InventoryMovementRequest(Guid.NewGuid(), 1, "Authorization test"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Manager)]
    [InlineData(SystemRoles.Staff)]
    public async Task Read_AllowedRole_ReturnsOk(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.GetAsync("/api/inventory/transactions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static HttpRequestMessage CreateRequest(string method, string url)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);

        if (method == "POST")
        {
            request.Content = JsonContent.Create(
                new InventoryMovementRequest(Guid.NewGuid(), 1, "Authorization test"));
        }

        return request;
    }
}
