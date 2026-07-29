using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.SalesOrders;

namespace VietProDev.MiniERP.Api.Tests.Integration.SalesOrders;

public sealed class SalesOrderPostgreSqlIntegrationTests
{
    private const string ConnectionStringEnvironmentVariable =
        "InventoryIntegrationTests__ConnectionString";
    private const string SalesOrderReferenceType = "SALES_ORDER";

    [PostgreSqlFact]
    public async Task ConfirmAsync_MultipleItems_ExportsInventoryOncePerItem()
    {
        var fixture = await SeedDraftOrderAsync();

        try
        {
            await using (var confirmationDbContext = CreateDbContext())
            {
                var service = new SalesOrderService(
                    confirmationDbContext,
                    NullLogger<SalesOrderService>.Instance);

                var response = await service.ConfirmAsync(fixture.SalesOrderId);

                Assert.Equal(SalesOrderStatus.Confirmed, response.Status);
                Assert.NotNull(response.ConfirmedAtUtc);
                Assert.Null(response.CancelledAtUtc);
                Assert.Equal(2, response.Items.Count);
            }

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.SalesOrderId);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .OrderBy(inventory => inventory.ProductId)
                .ToListAsync();
            var transactions = await verificationDbContext.StockTransactions
                .AsNoTracking()
                .Where(transaction =>
                    transaction.ReferenceType == SalesOrderReferenceType &&
                    transaction.ReferenceId == fixture.SalesOrderId)
                .OrderBy(transaction => transaction.ProductId)
                .ToListAsync();

            Assert.Equal(SalesOrderStatus.Confirmed, order.Status);
            Assert.NotNull(order.ConfirmedAtUtc);
            Assert.Null(order.CancelledAtUtc);

            Assert.Equal(2, inventories.Count);
            Assert.Equal(
                fixture.FirstProductInitialQuantity - fixture.FirstProductExportQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.FirstProductId).Quantity);
            Assert.Equal(
                fixture.SecondProductInitialQuantity - fixture.SecondProductExportQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.SecondProductId).Quantity);

            Assert.Equal(2, transactions.Count);
            var firstTransaction = Assert.Single(transactions, transaction =>
                transaction.ProductId == fixture.FirstProductId);
            Assert.Equal(StockTransactionType.Export, firstTransaction.Type);
            Assert.Equal(fixture.FirstProductExportQuantity, firstTransaction.Quantity);
            Assert.Equal(SalesOrderReferenceType, firstTransaction.ReferenceType);
            Assert.Equal(fixture.SalesOrderId, firstTransaction.ReferenceId);

            var secondTransaction = Assert.Single(transactions, transaction =>
                transaction.ProductId == fixture.SecondProductId);
            Assert.Equal(StockTransactionType.Export, secondTransaction.Type);
            Assert.Equal(fixture.SecondProductExportQuantity, secondTransaction.Quantity);
            Assert.Equal(SalesOrderReferenceType, secondTransaction.ReferenceType);
            Assert.Equal(fixture.SalesOrderId, secondTransaction.ReferenceId);
        }
        finally
        {
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task ConfirmAsync_InjectedFailure_RollsBackInventoryTransactionsAndOrderStatus()
    {
        var fixture = await SeedDraftOrderAsync();

        try
        {
            await using (var confirmationDbContext = CreateDbContext(
                new SalesOrderConfirmationFailureInterceptor()))
            {
                var service = new SalesOrderService(
                    confirmationDbContext,
                    NullLogger<SalesOrderService>.Instance);

                var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    service.ConfirmAsync(fixture.SalesOrderId));

                Assert.Equal(
                    "Injected sales order confirmation failure.",
                    exception.Message);
            }

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.SalesOrderId);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync();
            var transactionCount = await verificationDbContext.StockTransactions
                .CountAsync(transaction =>
                    transaction.ReferenceType == SalesOrderReferenceType &&
                    transaction.ReferenceId == fixture.SalesOrderId);

            Assert.Equal(SalesOrderStatus.Draft, order.Status);
            Assert.Null(order.ConfirmedAtUtc);
            Assert.Null(order.CancelledAtUtc);

            Assert.Equal(2, inventories.Count);
            Assert.Equal(
                fixture.FirstProductInitialQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.FirstProductId).Quantity);
            Assert.Equal(
                fixture.SecondProductInitialQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.SecondProductId).Quantity);
            Assert.Equal(0, transactionCount);
        }
        finally
        {
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task ConfirmAsync_ConcurrentRequests_ExportsInventoryOnlyOnce()
    {
        var fixture = await SeedDraftOrderAsync();
        using var timeoutCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            await using var firstDbContext = CreateDbContext();
            await using var secondDbContext = CreateDbContext();
            var firstService = new SalesOrderService(
                firstDbContext,
                NullLogger<SalesOrderService>.Instance);
            var secondService = new SalesOrderService(
                secondDbContext,
                NullLogger<SalesOrderService>.Instance);
            var startSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var firstConfirmationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await firstService.ConfirmAsync(
                    fixture.SalesOrderId,
                    timeoutCancellation.Token);
            });
            var secondConfirmationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await secondService.ConfirmAsync(
                    fixture.SalesOrderId,
                    timeoutCancellation.Token);
            });

            startSignal.SetResult();
            var results = await Task.WhenAll(
                firstConfirmationTask,
                secondConfirmationTask);

            Assert.Single(results, exception => exception is null);
            Assert.Single(results, exception => exception is ConflictException);

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.SalesOrderId,
                    timeoutCancellation.Token);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync(timeoutCancellation.Token);
            var transactions = await verificationDbContext.StockTransactions
                .AsNoTracking()
                .Where(transaction =>
                    transaction.ReferenceType == SalesOrderReferenceType &&
                    transaction.ReferenceId == fixture.SalesOrderId)
                .ToListAsync(timeoutCancellation.Token);

            Assert.Equal(SalesOrderStatus.Confirmed, order.Status);
            Assert.NotNull(order.ConfirmedAtUtc);
            Assert.Null(order.CancelledAtUtc);
            Assert.Equal(2, inventories.Count);
            Assert.Equal(
                fixture.FirstProductInitialQuantity - fixture.FirstProductExportQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.FirstProductId).Quantity);
            Assert.Equal(
                fixture.SecondProductInitialQuantity - fixture.SecondProductExportQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.SecondProductId).Quantity);
            Assert.Equal(2, transactions.Count);
            Assert.Single(transactions, transaction =>
                transaction.ProductId == fixture.FirstProductId &&
                transaction.Type == StockTransactionType.Export &&
                transaction.Quantity == fixture.FirstProductExportQuantity);
            Assert.Single(transactions, transaction =>
                transaction.ProductId == fixture.SecondProductId &&
                transaction.Type == StockTransactionType.Export &&
                transaction.Quantity == fixture.SecondProductExportQuantity);
        }
        finally
        {
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task ConfirmAndCancelAsync_ConcurrentRequests_OnlyOneTransitionSucceeds()
    {
        var fixture = await SeedDraftOrderAsync();
        using var timeoutCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            await using var confirmationDbContext = CreateDbContext();
            await using var cancellationDbContext = CreateDbContext();
            var confirmationService = new SalesOrderService(
                confirmationDbContext,
                NullLogger<SalesOrderService>.Instance);
            var cancellationService = new SalesOrderService(
                cancellationDbContext,
                NullLogger<SalesOrderService>.Instance);
            var startSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var confirmationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await confirmationService.ConfirmAsync(
                    fixture.SalesOrderId,
                    timeoutCancellation.Token);
            });
            var cancellationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await cancellationService.CancelAsync(
                    fixture.SalesOrderId,
                    timeoutCancellation.Token);
            });

            startSignal.SetResult();
            var results = await Task.WhenAll(confirmationTask, cancellationTask);

            Assert.Single(results, exception => exception is null);
            Assert.Single(results, exception => exception is ConflictException);

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.SalesOrderId,
                    timeoutCancellation.Token);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync(timeoutCancellation.Token);
            var transactions = await verificationDbContext.StockTransactions
                .AsNoTracking()
                .Where(transaction =>
                    transaction.ReferenceType == SalesOrderReferenceType &&
                    transaction.ReferenceId == fixture.SalesOrderId)
                .ToListAsync(timeoutCancellation.Token);

            Assert.Equal(2, inventories.Count);
            if (results[0] is null)
            {
                Assert.Equal(SalesOrderStatus.Confirmed, order.Status);
                Assert.NotNull(order.ConfirmedAtUtc);
                Assert.Null(order.CancelledAtUtc);
                Assert.Equal(
                    fixture.FirstProductInitialQuantity - fixture.FirstProductExportQuantity,
                    inventories.Single(inventory =>
                        inventory.ProductId == fixture.FirstProductId).Quantity);
                Assert.Equal(
                    fixture.SecondProductInitialQuantity - fixture.SecondProductExportQuantity,
                    inventories.Single(inventory =>
                        inventory.ProductId == fixture.SecondProductId).Quantity);
                Assert.Equal(2, transactions.Count);
                Assert.Single(transactions, transaction =>
                    transaction.ProductId == fixture.FirstProductId &&
                    transaction.Type == StockTransactionType.Export &&
                    transaction.Quantity == fixture.FirstProductExportQuantity);
                Assert.Single(transactions, transaction =>
                    transaction.ProductId == fixture.SecondProductId &&
                    transaction.Type == StockTransactionType.Export &&
                    transaction.Quantity == fixture.SecondProductExportQuantity);
            }
            else
            {
                Assert.Equal(SalesOrderStatus.Cancelled, order.Status);
                Assert.Null(order.ConfirmedAtUtc);
                Assert.NotNull(order.CancelledAtUtc);
                Assert.Equal(
                    fixture.FirstProductInitialQuantity,
                    inventories.Single(inventory =>
                        inventory.ProductId == fixture.FirstProductId).Quantity);
                Assert.Equal(
                    fixture.SecondProductInitialQuantity,
                    inventories.Single(inventory =>
                        inventory.ProductId == fixture.SecondProductId).Quantity);
                Assert.Empty(transactions);
            }
        }
        finally
        {
            await CleanupAsync(fixture);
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

    private static AppDbContext CreateDbContext(
        IInterceptor? interceptor = null)
    {
        var connectionString = Environment.GetEnvironmentVariable(
            ConnectionStringEnvironmentVariable)
            ?? throw new InvalidOperationException(
                $"Environment variable '{ConnectionStringEnvironmentVariable}' is not configured.");
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString);

        if (interceptor is not null)
        {
            optionsBuilder.AddInterceptors(interceptor);
        }

        return new AppDbContext(optionsBuilder.Options);
    }

    private static async Task<SalesOrderFixture> SeedDraftOrderAsync()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();

        var suffix = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Sales order integration category {suffix}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = $"Sales order integration unit {suffix}",
            Symbol = "soit",
            IsActive = true
        };
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Name = $"Sales order integration customer {suffix}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var firstProduct = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "first",
            now,
            sellingPrice: 15.00m);
        var secondProduct = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "second",
            now,
            sellingPrice: 10.00m);
        var firstInventory = new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = firstProduct.Id,
            Quantity = 10.250m,
            UpdatedAtUtc = now
        };
        var secondInventory = new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = secondProduct.Id,
            Quantity = 20.500m,
            UpdatedAtUtc = now
        };
        var salesOrder = new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"SO-IT-{suffix}",
            CustomerId = customer.Id,
            Status = SalesOrderStatus.Draft,
            PaymentStatus = PaymentStatus.Unpaid,
            TotalAmount = 72.50m,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Items =
            [
                new SalesOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = firstProduct.Id,
                    Quantity = 2.500m,
                    UnitPrice = 15.00m,
                    LineTotal = 37.50m
                },
                new SalesOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = secondProduct.Id,
                    Quantity = 3.500m,
                    UnitPrice = 10.00m,
                    LineTotal = 35.00m
                }
            ]
        };

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Customers.Add(customer);
        dbContext.Products.AddRange(firstProduct, secondProduct);
        dbContext.Inventory.AddRange(firstInventory, secondInventory);
        dbContext.SalesOrders.Add(salesOrder);
        await dbContext.SaveChangesAsync();

        return new SalesOrderFixture(
            salesOrder.Id,
            customer.Id,
            category.Id,
            unit.Id,
            firstProduct.Id,
            secondProduct.Id,
            firstInventory.Quantity,
            secondInventory.Quantity,
            2.500m,
            3.500m);
    }

    private static Product CreateProduct(
        Guid categoryId,
        Guid unitId,
        string suffix,
        string variant,
        DateTimeOffset now,
        decimal sellingPrice) =>
        new()
        {
            Id = Guid.NewGuid(),
            CategoryId = categoryId,
            UnitId = unitId,
            Sku = $"SO-IT-{variant}-{suffix}",
            Name = $"Sales order integration product {variant} {suffix}",
            CostPrice = 5.00m,
            SellingPrice = sellingPrice,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

    private static async Task CleanupAsync(SalesOrderFixture fixture)
    {
        await using var dbContext = CreateDbContext();

        await dbContext.StockTransactions
            .Where(transaction =>
                transaction.ReferenceType == SalesOrderReferenceType &&
                transaction.ReferenceId == fixture.SalesOrderId)
            .ExecuteDeleteAsync();
        await dbContext.SalesOrderItems
            .Where(item => item.SalesOrderId == fixture.SalesOrderId)
            .ExecuteDeleteAsync();
        await dbContext.SalesOrders
            .Where(order => order.Id == fixture.SalesOrderId)
            .ExecuteDeleteAsync();
        await dbContext.Inventory
            .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
            .ExecuteDeleteAsync();
        await dbContext.Products
            .Where(product => fixture.ProductIds.Contains(product.Id))
            .ExecuteDeleteAsync();
        await dbContext.Customers
            .Where(customer => customer.Id == fixture.CustomerId)
            .ExecuteDeleteAsync();
        await dbContext.Categories
            .Where(category => category.Id == fixture.CategoryId)
            .ExecuteDeleteAsync();
        await dbContext.Units
            .Where(unit => unit.Id == fixture.UnitId)
            .ExecuteDeleteAsync();
    }

    private sealed record SalesOrderFixture(
        Guid SalesOrderId,
        Guid CustomerId,
        Guid CategoryId,
        Guid UnitId,
        Guid FirstProductId,
        Guid SecondProductId,
        decimal FirstProductInitialQuantity,
        decimal SecondProductInitialQuantity,
        decimal FirstProductExportQuantity,
        decimal SecondProductExportQuantity)
    {
        public Guid[] ProductIds => [FirstProductId, SecondProductId];
    }

    private sealed class SalesOrderConfirmationFailureInterceptor :
        SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<StockTransaction>()
                .Any(entry => entry.State == EntityState.Added) == true)
            {
                throw new InvalidOperationException(
                    "Injected sales order confirmation failure.");
            }

            return base.SavingChangesAsync(
                eventData,
                result,
                cancellationToken);
        }
    }

    private sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(
                    ConnectionStringEnvironmentVariable)))
            {
                Skip =
                    $"Set '{ConnectionStringEnvironmentVariable}' to run PostgreSQL integration tests.";
            }
        }
    }
}
