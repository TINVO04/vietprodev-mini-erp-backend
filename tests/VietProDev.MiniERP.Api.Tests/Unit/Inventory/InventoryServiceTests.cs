using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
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
        var service = CreateService(dbContext);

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
        var service = CreateService(dbContext);

        var result = await service.GetByProductIdAsync(product.Id);

        Assert.Equal(0, result.Quantity);
        Assert.Null(result.UpdatedAtUtc);
        Assert.Empty(await dbContext.Inventory.ToListAsync());
    }

    [Fact]
    public async Task GetByProductIdAsync_MissingProduct_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByProductIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetByProductIdAsync_InactiveProduct_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext, isActive: false);
        var service = CreateService(dbContext);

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
        var service = CreateService(dbContext);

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

    [Fact]
    public async Task ImportAsync_ProductWithoutInventory_CreatesInventoryAndTransaction()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext);
        var service = CreateService(dbContext);

        var result = await service.ImportAsync(new(
            product.Id,
            10.500m,
            "  Opening inventory balance  "));

        Assert.Equal(10.500m, result.Quantity);
        var inventory = await dbContext.Inventory.SingleAsync();
        Assert.Equal(product.Id, inventory.ProductId);
        Assert.Equal(10.500m, inventory.Quantity);

        var transaction = await dbContext.StockTransactions.SingleAsync();
        Assert.Equal(StockTransactionType.Import, transaction.Type);
        Assert.Equal(10.500m, transaction.Quantity);
        Assert.Equal("Opening inventory balance", transaction.Reason);
        Assert.Equal("MANUAL", transaction.ReferenceType);
        Assert.Null(transaction.ReferenceId);
    }

    [Fact]
    public async Task ImportAsync_ProductWithInventory_IncreasesQuantityAndCreatesTransaction()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext);
        dbContext.Inventory.Add(new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 5,
            UpdatedAtUtc = DateTimeOffset.UtcNow.AddDays(-1)
        });
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.ImportAsync(new(
            product.Id,
            2.250m,
            "Manual inventory import"));

        Assert.Equal(7.250m, result.Quantity);
        Assert.Equal(7.250m, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Equal(1, await dbContext.StockTransactions.CountAsync());
    }

    [Fact]
    public async Task ImportAsync_InactiveProduct_ThrowsWithoutCreatingInventoryOrTransaction()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext, isActive: false);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.ImportAsync(new(
                product.Id,
                1,
                "Manual inventory import")));

        Assert.Empty(await dbContext.Inventory.ToListAsync());
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ExportAsync_SufficientInventory_DecreasesQuantityAndCreatesTransaction()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductWithInventoryAsync(dbContext, 10);
        var service = CreateService(dbContext);

        var result = await service.ExportAsync(new(
            product.Id,
            3.250m,
            "  Manual inventory export  "));

        Assert.Equal(6.750m, result.Quantity);
        Assert.Equal(6.750m, (await dbContext.Inventory.SingleAsync()).Quantity);

        var transaction = await dbContext.StockTransactions.SingleAsync();
        Assert.Equal(StockTransactionType.Export, transaction.Type);
        Assert.Equal(3.250m, transaction.Quantity);
        Assert.Equal("Manual inventory export", transaction.Reason);
        Assert.Equal("MANUAL", transaction.ReferenceType);
        Assert.Null(transaction.ReferenceId);
    }

    [Fact]
    public async Task ExportAsync_ExactInventory_LeavesZeroAndCreatesTransaction()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductWithInventoryAsync(dbContext, 5);
        var service = CreateService(dbContext);

        var result = await service.ExportAsync(new(
            product.Id,
            5,
            "Export remaining stock"));

        Assert.Equal(0, result.Quantity);
        Assert.Equal(0, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Equal(1, await dbContext.StockTransactions.CountAsync());
    }

    [Fact]
    public async Task ExportAsync_MissingInventory_ThrowsWithoutCreatingTransaction()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.ExportAsync(new(
                product.Id,
                1,
                "Manual inventory export")));

        Assert.Empty(await dbContext.Inventory.ToListAsync());
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ExportAsync_InsufficientInventory_LeavesInventoryAndHistoryUnchanged()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductWithInventoryAsync(dbContext, 2);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.ExportAsync(new(
                product.Id,
                2.001m,
                "Manual inventory export")));

        Assert.Equal(2, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ExportAsync_InactiveProduct_ThrowsWithoutChangingInventoryOrHistory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductWithInventoryAsync(dbContext, 5, isActive: false);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.ExportAsync(new(
                product.Id,
                1,
                "Manual inventory export")));

        Assert.Equal(5, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    private static InventoryService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<InventoryService>.Instance);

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

    private static async Task<Product> SeedProductWithInventoryAsync(
        AppDbContext dbContext,
        decimal quantity,
        bool isActive = true)
    {
        var product = await SeedProductAsync(dbContext, isActive);
        dbContext.Inventory.Add(new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = quantity,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();

        return product;
    }
}
