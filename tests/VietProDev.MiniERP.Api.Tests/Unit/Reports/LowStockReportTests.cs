using Microsoft.Extensions.Options;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Reports;
using VietProDev.MiniERP.Api.Features.Reports.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class LowStockReportTests
{
    [Fact]
    public void ReportOptions_DefaultThreshold_IsTen()
    {
        var options = new ReportOptions();

        Assert.Equal(10m, options.LowStockThreshold);
    }

    [Fact]
    public async Task GetLowStockAsync_ReturnsActiveProductsAtOrBelowThresholdInStableOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var fixture = AddProductFixture(dbContext);
        AddProduct(dbContext, fixture, "SKU-MISSING", "Missing inventory", true, null);
        AddProduct(dbContext, fixture, "SKU-FIVE", "Five units", true, 5m);
        AddProduct(dbContext, fixture, "SKU-TEN-B", "Ten units B", true, 10m);
        AddProduct(dbContext, fixture, "SKU-TEN-A", "Ten units A", true, 10m);
        AddProduct(dbContext, fixture, "SKU-ELEVEN", "Above threshold", true, 11m);
        AddProduct(dbContext, fixture, "SKU-INACTIVE", "Inactive product", false, 1m);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext, threshold: 10m);

        var result = await service.GetLowStockAsync();

        Assert.Collection(
            result,
            item => AssertLowStockItem(item, "SKU-MISSING", 0m, 10m),
            item => AssertLowStockItem(item, "SKU-FIVE", 5m, 10m),
            item => AssertLowStockItem(item, "SKU-TEN-A", 10m, 10m),
            item => AssertLowStockItem(item, "SKU-TEN-B", 10m, 10m));
        Assert.All(result, item =>
        {
            Assert.Equal(fixture.Unit.Id, item.UnitId);
            Assert.Equal(fixture.Unit.Name, item.UnitName);
            Assert.Equal(fixture.Unit.Symbol, item.UnitSymbol);
        });
    }

    [Fact]
    public async Task GetLowStockAsync_CustomThreshold_IsAppliedToFilterAndResponse()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var fixture = AddProductFixture(dbContext);
        AddProduct(dbContext, fixture, "SKU-2.500", "At custom threshold", true, 2.500m);
        AddProduct(dbContext, fixture, "SKU-2.501", "Above custom threshold", true, 2.501m);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext, threshold: 2.500m);

        var result = await service.GetLowStockAsync();

        var item = Assert.Single(result);
        AssertLowStockItem(item, "SKU-2.500", 2.500m, 2.500m);
    }

    private static ReportService CreateService(AppDbContext dbContext, decimal threshold) =>
        new(
            dbContext,
            Options.Create(new ReportOptions
            {
                LowStockThreshold = threshold
            }),
            TimeProvider.System);

    private static ProductFixture AddProductFixture(AppDbContext dbContext)
    {
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Report category {Guid.NewGuid():N}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = "Piece",
            Symbol = "pc",
            IsActive = true
        };

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        return new ProductFixture(category, unit);
    }

    private static void AddProduct(
        AppDbContext dbContext,
        ProductFixture fixture,
        string sku,
        string name,
        bool isActive,
        decimal? quantity)
    {
        var now = DateTimeOffset.UtcNow;
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = name,
            Sku = sku,
            CostPrice = 1,
            SellingPrice = 2,
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Category = fixture.Category,
            Unit = fixture.Unit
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

    private static void AssertLowStockItem(
        LowStockProductResponse item,
        string expectedSku,
        decimal expectedQuantity,
        decimal expectedThreshold)
    {
        Assert.Equal(expectedSku, item.Sku);
        Assert.Equal(expectedQuantity, item.CurrentQuantity);
        Assert.Equal(expectedThreshold, item.Threshold);
    }

    private sealed record ProductFixture(Category Category, Unit Unit);
}
