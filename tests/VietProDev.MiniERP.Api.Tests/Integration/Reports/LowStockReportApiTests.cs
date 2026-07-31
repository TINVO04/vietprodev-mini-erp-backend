using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Reports;
using VietProDev.MiniERP.Api.Features.Reports.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Reports;

public sealed class LowStockReportApiTests
{
    [Fact]
    public async Task GetLowStock_WithoutToken_ReturnsUnifiedUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/reports/inventory-low-stock");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Equal(
            "Authentication is required or the access token is invalid.",
            body.Message);
    }

    [Fact]
    public async Task GetLowStock_StaffRole_ReturnsUnifiedForbidden()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Staff);

        var response = await client.GetAsync("/api/reports/inventory-low-stock");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Equal("You do not have permission to access this resource.", body.Message);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Manager)]
    [InlineData(SystemRoles.Accountant)]
    public async Task GetLowStock_AllowedRole_ReturnsOk(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.GetAsync("/api/reports/inventory-low-stock");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetLowStock_ReturnsActiveProductsAtOrBelowConfiguredThreshold()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Manager);
        await SeedProductsAsync(factory);

        var response = await client.GetAsync("/api/reports/inventory-low-stock");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<
            ApiResponse<IReadOnlyList<LowStockProductResponse>>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.NotNull(body.Data);
        Assert.Collection(
            body.Data,
            item =>
            {
                Assert.Equal("API-LOW-MISSING", item.Sku);
                Assert.Equal(0m, item.CurrentQuantity);
                Assert.Equal(ReportOptions.DefaultLowStockThreshold, item.Threshold);
            },
            item =>
            {
                Assert.Equal("API-LOW-TEN", item.Sku);
                Assert.Equal(10m, item.CurrentQuantity);
                Assert.Equal(ReportOptions.DefaultLowStockThreshold, item.Threshold);
                Assert.Equal("Piece", item.UnitName);
                Assert.Equal("pc", item.UnitSymbol);
            });
    }

    private static async Task SeedProductsAsync(MiniErpApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"API report category {Guid.NewGuid():N}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = "Piece",
            Symbol = "pc",
            IsActive = true
        };

        AddProduct(dbContext, category, unit, "API-LOW-MISSING", true, null);
        AddProduct(dbContext, category, unit, "API-LOW-TEN", true, 10m);
        AddProduct(dbContext, category, unit, "API-ABOVE", true, 10.001m);
        AddProduct(dbContext, category, unit, "API-INACTIVE", false, 1m);
        await dbContext.SaveChangesAsync();
    }

    private static void AddProduct(
        AppDbContext dbContext,
        Category category,
        Unit unit,
        string sku,
        bool isActive,
        decimal? quantity)
    {
        var now = DateTimeOffset.UtcNow;
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = $"Product {sku}",
            Sku = sku,
            CostPrice = 1,
            SellingPrice = 2,
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Category = category,
            Unit = unit
        };

        dbContext.Products.Add(product);
        if (quantity.HasValue)
        {
            dbContext.Inventory.Add(new Inventory
            {
                Id = Guid.NewGuid(),
                Product = product,
                Quantity = quantity.Value,
                UpdatedAtUtc = now
            });
        }
    }
}
