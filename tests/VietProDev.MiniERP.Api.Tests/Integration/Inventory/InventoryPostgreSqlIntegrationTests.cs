using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Inventory;
using VietProDev.MiniERP.Api.Features.Inventory.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class InventoryPostgreSqlIntegrationTests
{
    private const string ConnectionStringEnvironmentVariable =
        "InventoryIntegrationTests__ConnectionString";

    [PostgreSqlFact]
    public async Task ExportAsync_ConcurrentRequests_OnlyOneSucceedsWithoutNegativeInventory()
    {
        var productId = await SeedProductAsync(initialQuantity: 10);

        try
        {
            await using var firstDbContext = CreateDbContext();
            await using var secondDbContext = CreateDbContext();
            var firstService = CreateService(firstDbContext);
            var secondService = CreateService(secondDbContext);
            var request = new InventoryMovementRequest(
                productId,
                7,
                "Concurrent export verification");

            var firstExport = CaptureExceptionAsync(() => firstService.ExportAsync(request));
            var secondExport = CaptureExceptionAsync(() => secondService.ExportAsync(request));
            var exceptions = await Task.WhenAll(firstExport, secondExport);

            Assert.Single(exceptions, exception => exception is null);
            Assert.Single(exceptions, exception => exception is ConflictException);

            await using var verificationDbContext = CreateDbContext();
            var inventoryQuantity = await verificationDbContext.Inventory
                .Where(inventory => inventory.ProductId == productId)
                .Select(inventory => inventory.Quantity)
                .SingleAsync();
            var exportTransactionCount = await verificationDbContext.StockTransactions
                .CountAsync(transaction =>
                    transaction.ProductId == productId &&
                    transaction.Type == StockTransactionType.Export);

            Assert.Equal(3, inventoryQuantity);
            Assert.Equal(1, exportTransactionCount);
        }
        finally
        {
            await CleanupProductAsync(productId);
        }
    }

    [PostgreSqlFact]
    public async Task ImportAsync_ConcurrentRequests_AccumulatesBothQuantitiesAndTransactions()
    {
        var productId = await SeedProductAsync();

        try
        {
            await using var firstDbContext = CreateDbContext();
            await using var secondDbContext = CreateDbContext();
            var firstService = CreateService(firstDbContext);
            var secondService = CreateService(secondDbContext);
            var request = new InventoryMovementRequest(
                productId,
                7,
                "Concurrent import verification");

            var results = await Task.WhenAll(
                firstService.ImportAsync(request),
                secondService.ImportAsync(request));

            await using var verificationDbContext = CreateDbContext();
            var inventories = await verificationDbContext.Inventory
                .Where(inventory => inventory.ProductId == productId)
                .ToListAsync();
            var importTransactionCount = await verificationDbContext.StockTransactions
                .CountAsync(transaction =>
                    transaction.ProductId == productId &&
                    transaction.Type == StockTransactionType.Import);

            Assert.Equal(2, results.Length);
            Assert.Single(inventories);
            Assert.Equal(14, inventories[0].Quantity);
            Assert.Equal(2, importTransactionCount);
        }
        finally
        {
            await CleanupProductAsync(productId);
        }
    }

    [PostgreSqlFact]
    public async Task ExportAsync_TransactionInsertFails_RollsBackInventoryDecrement()
    {
        var productId = await SeedProductAsync(initialQuantity: 10);

        try
        {
            await using (var dbContext = CreateDbContext())
            {
                var service = CreateService(dbContext);

                await Assert.ThrowsAnyAsync<Exception>(() =>
                    service.ExportAsync(new InventoryMovementRequest(
                        productId,
                        2,
                        new string('r', 501))));
            }

            await using var verificationDbContext = CreateDbContext();
            var inventoryQuantity = await verificationDbContext.Inventory
                .Where(inventory => inventory.ProductId == productId)
                .Select(inventory => inventory.Quantity)
                .SingleAsync();
            var transactionCount = await verificationDbContext.StockTransactions
                .CountAsync(transaction => transaction.ProductId == productId);

            Assert.Equal(10, inventoryQuantity);
            Assert.Equal(0, transactionCount);
        }
        finally
        {
            await CleanupProductAsync(productId);
        }
    }

    private static async Task<Exception?> CaptureExceptionAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static InventoryService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<InventoryService>.Instance);

    private static AppDbContext CreateDbContext()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            ConnectionStringEnvironmentVariable)
            ?? throw new InvalidOperationException(
                $"Environment variable '{ConnectionStringEnvironmentVariable}' is not configured.");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new AppDbContext(options);
    }

    private static async Task<Guid> SeedProductAsync(decimal? initialQuantity = null)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();

        var suffix = Guid.NewGuid().ToString("N");
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Inventory integration category {suffix}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = $"Inventory integration unit {suffix}",
            Symbol = "it",
            IsActive = true
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            CategoryId = category.Id,
            UnitId = unit.Id,
            Sku = $"INV-IT-{suffix}",
            Name = $"Inventory integration product {suffix}",
            CostPrice = 1,
            SellingPrice = 2,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Products.Add(product);

        if (initialQuantity.HasValue)
        {
            dbContext.Inventory.Add(new Inventory
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Quantity = initialQuantity.Value,
                UpdatedAtUtc = DateTimeOffset.UtcNow
            });
        }

        await dbContext.SaveChangesAsync();
        return product.Id;
    }

    private static async Task CleanupProductAsync(Guid productId)
    {
        await using var dbContext = CreateDbContext();
        var product = await dbContext.Products
            .SingleOrDefaultAsync(existingProduct => existingProduct.Id == productId);

        if (product is null)
        {
            return;
        }

        await dbContext.StockTransactions
            .Where(transaction => transaction.ProductId == productId)
            .ExecuteDeleteAsync();
        await dbContext.Inventory
            .Where(inventory => inventory.ProductId == productId)
            .ExecuteDeleteAsync();

        var categoryId = product.CategoryId;
        var unitId = product.UnitId;
        dbContext.Products.Remove(product);
        await dbContext.SaveChangesAsync();

        await dbContext.Categories
            .Where(category => category.Id == categoryId)
            .ExecuteDeleteAsync();
        await dbContext.Units
            .Where(unit => unit.Id == unitId)
            .ExecuteDeleteAsync();
    }

    private sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(
                    ConnectionStringEnvironmentVariable)))
            {
                Skip = $"Set '{ConnectionStringEnvironmentVariable}' to run PostgreSQL integration tests.";
            }
        }
    }
}
