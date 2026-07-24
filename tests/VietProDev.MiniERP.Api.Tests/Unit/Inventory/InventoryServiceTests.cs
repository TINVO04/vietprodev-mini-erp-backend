using Microsoft.EntityFrameworkCore;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Inventory;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class InventoryServiceTests
{
    [Fact]
    public async Task GetByProductIdAsync_ProductWithInventory_ReturnsCurrentQuantity()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext);
        var updatedAtUtc = DateTimeOffset.UtcNow;
        dbContext.Inventory.Add(new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 15.500m,
            UpdatedAtUtc = updatedAtUtc
        });
        await dbContext.SaveChangesAsync();
        var service = new InventoryService(dbContext);

        var result = await service.GetByProductIdAsync(product.Id);

        Assert.Equal(product.Id, result.ProductId);
        Assert.Equal(product.Name, result.ProductName);
        Assert.Equal(product.Sku, result.ProductSku);
        Assert.Equal(15.500m, result.Quantity);
        Assert.Equal(updatedAtUtc, result.UpdatedAtUtc);
    }

    [Fact]
    public async Task GetByProductIdAsync_ProductWithoutInventory_ReturnsZeroWithoutCreatingInventory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext);
        var service = new InventoryService(dbContext);

        var result = await service.GetByProductIdAsync(product.Id);

        Assert.Equal(0, result.Quantity);
        Assert.Null(result.UpdatedAtUtc);
        Assert.Empty(await dbContext.Inventory.ToListAsync());
    }

    [Fact]
    public async Task GetByProductIdAsync_MissingProduct_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = new InventoryService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByProductIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetByProductIdAsync_InactiveProduct_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext, isActive: false);
        var service = new InventoryService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByProductIdAsync(product.Id));
    }

    [Fact]
    public async Task GetTransactionsAsync_ReturnsNewestFirstWithProductInformation()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext);
        var olderTransaction = new StockTransaction
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Type = StockTransactionType.Import,
            Quantity = 10,
            Reason = "Opening inventory balance",
            CreatedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-10)
        };
        var newerTransaction = new StockTransaction
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Type = StockTransactionType.Export,
            Quantity = 2,
            Reason = "Damaged stock adjustment",
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        dbContext.StockTransactions.AddRange(olderTransaction, newerTransaction);
        await dbContext.SaveChangesAsync();
        var service = new InventoryService(dbContext);

        var result = await service.GetTransactionsAsync();

        Assert.Collection(
            result,
            transaction =>
            {
                Assert.Equal(newerTransaction.Id, transaction.Id);
                Assert.Equal(product.Name, transaction.ProductName);
                Assert.Equal(product.Sku, transaction.ProductSku);
                Assert.Equal(StockTransactionType.Export, transaction.Type);
            },
            transaction => Assert.Equal(olderTransaction.Id, transaction.Id));
    }

    private static async Task<Product> SeedProductAsync(
        AppDbContext dbContext,
        bool isActive = true)
    {
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Electronics",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = "Piece",
            Symbol = "pcs",
            IsActive = true
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Laptop",
            Sku = "LAPTOP-001",
            CostPrice = 1000,
            SellingPrice = 1200,
            IsActive = isActive,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow,
            CategoryId = category.Id,
            UnitId = unit.Id
        };

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync();

        return product;
    }
}
