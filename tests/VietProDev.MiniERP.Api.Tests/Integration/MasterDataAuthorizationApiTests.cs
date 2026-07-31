using System.Net;
using System.Net.Http.Json;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Categories.Dtos;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;
using VietProDev.MiniERP.Api.Features.Suppliers.Dtos;
using VietProDev.MiniERP.Api.Features.Units.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration;

public sealed class MasterDataAuthorizationApiTests
{
    [Theory]
    [InlineData("/api/customers")]
    [InlineData("/api/suppliers")]
    [InlineData("/api/products")]
    [InlineData("/api/categories")]
    [InlineData("/api/units")]
    public async Task Read_WithoutToken_ReturnsUnifiedUnauthorized(string url)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(url);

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
    [InlineData(SystemRoles.Staff)]
    [InlineData(SystemRoles.Accountant)]
    public async Task Write_DisallowedRole_ReturnsUnifiedForbidden(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.PostAsJsonAsync(
            "/api/categories",
            new CreateCategoryRequest($"Category {Guid.NewGuid():N}", null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Equal("You do not have permission to access this resource.", body.Message);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Manager)]
    [InlineData(SystemRoles.Staff)]
    [InlineData(SystemRoles.Accountant)]
    public async Task Read_AllowedRole_ReturnsOk(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.GetAsync("/api/categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Manager)]
    public async Task Write_AllowedRole_CreatesMasterData(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var categoryResponse = await client.PostAsJsonAsync(
            "/api/categories",
            new CreateCategoryRequest($"Category {Guid.NewGuid():N}", null));
        var unitResponse = await client.PostAsJsonAsync(
            "/api/units",
            new CreateUnitRequest($"Unit {Guid.NewGuid():N}", null));
        var customerResponse = await client.PostAsJsonAsync(
            "/api/customers",
            new CreateCustomerRequest(
                $"Customer {Guid.NewGuid():N}",
                null,
                $"09{Random.Shared.Next(10000000, 99999999)}",
                null));
        var supplierResponse = await client.PostAsJsonAsync(
            "/api/suppliers",
            new CreateSupplierRequest(
                $"Supplier {Guid.NewGuid():N}",
                null,
                $"08{Random.Shared.Next(10000000, 99999999)}",
                null));

        Assert.Equal(HttpStatusCode.Created, categoryResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, unitResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, customerResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, supplierResponse.StatusCode);
    }
}
