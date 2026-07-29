using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Products;
using VietProDev.MiniERP.Api.Features.PurchaseOrders;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;
using VietProDev.MiniERP.Api.Features.Suppliers;

namespace VietProDev.MiniERP.Api.Tests.Integration.PurchaseOrders;

public sealed class PurchaseOrderPostgreSqlIntegrationTests
{
    private const string ConnectionStringEnvironmentVariable =
        "InventoryIntegrationTests__ConnectionString";
    private const string PurchaseOrderReferenceType = "PURCHASE_ORDER";

    [PostgreSqlFact]
    public async Task ConfirmAsync_MultipleItems_ImportsNewAndExistingInventoryOncePerItem()
    {
        var fixture = await SeedDraftOrderAsync();

        try
        {
            await using (var confirmationDbContext = CreateDbContext())
            {
                var service = new PurchaseOrderService(
                    confirmationDbContext,
                    NullLogger<PurchaseOrderService>.Instance);

                var response = await service.ConfirmAsync(fixture.PurchaseOrderId);

                Assert.Equal(PurchaseOrderStatus.Confirmed, response.Status);
                Assert.NotNull(response.ConfirmedAtUtc);
                Assert.Null(response.CancelledAtUtc);
                Assert.Equal(2, response.Items.Count);
            }

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.PurchaseOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.PurchaseOrderId);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .OrderBy(inventory => inventory.ProductId)
                .ToListAsync();
            var transactions = await verificationDbContext.StockTransactions
                .AsNoTracking()
                .Where(transaction =>
                    transaction.ReferenceType == PurchaseOrderReferenceType &&
                    transaction.ReferenceId == fixture.PurchaseOrderId)
                .OrderBy(transaction => transaction.ProductId)
                .ToListAsync();

            Assert.Equal(PurchaseOrderStatus.Confirmed, order.Status);
            Assert.NotNull(order.ConfirmedAtUtc);
            Assert.Null(order.CancelledAtUtc);

            Assert.Equal(2, inventories.Count);
            Assert.Equal(
                fixture.NewInventoryQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.NewInventoryProductId).Quantity);
            var existingInventory = inventories.Single(inventory =>
                inventory.ProductId == fixture.ExistingInventoryProductId);
            Assert.Equal(fixture.ExistingInventoryId, existingInventory.Id);
            Assert.Equal(
                fixture.ExistingInventoryInitialQuantity +
                fixture.ExistingInventoryImportQuantity,
                existingInventory.Quantity);

            Assert.Equal(2, transactions.Count);
            var newInventoryTransactions = transactions.Where(transaction =>
                transaction.ProductId == fixture.NewInventoryProductId);
            var newInventoryTransaction = Assert.Single(newInventoryTransactions);
            Assert.Equal(StockTransactionType.Import, newInventoryTransaction.Type);
            Assert.Equal(
                fixture.NewInventoryQuantity,
                newInventoryTransaction.Quantity);

            var existingInventoryTransactions = transactions.Where(transaction =>
                transaction.ProductId == fixture.ExistingInventoryProductId);
            var existingInventoryTransaction = Assert.Single(existingInventoryTransactions);
            Assert.Equal(StockTransactionType.Import, existingInventoryTransaction.Type);
            Assert.Equal(
                fixture.ExistingInventoryImportQuantity,
                existingInventoryTransaction.Quantity);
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

        try
        {
            await using var confirmationDbContext = CreateDbContext();
            await using var cancellationDbContext = CreateDbContext();
            var confirmationService = new PurchaseOrderService(
                confirmationDbContext,
                NullLogger<PurchaseOrderService>.Instance);
            var cancellationService = new PurchaseOrderService(
                cancellationDbContext,
                NullLogger<PurchaseOrderService>.Instance);
            var startSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var confirmationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task;
                await confirmationService.ConfirmAsync(fixture.PurchaseOrderId);
            });
            var cancellationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task;
                await cancellationService.CancelAsync(fixture.PurchaseOrderId);
            });

            startSignal.SetResult();
            var results = await Task.WhenAll(confirmationTask, cancellationTask);

            Assert.Single(results, exception => exception is null);
            Assert.Single(results, exception => exception is ConflictException);

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.PurchaseOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.PurchaseOrderId);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync();
            var transactions = await verificationDbContext.StockTransactions
                .AsNoTracking()
                .Where(transaction =>
                    transaction.ReferenceType == PurchaseOrderReferenceType &&
                    transaction.ReferenceId == fixture.PurchaseOrderId)
                .ToListAsync();

            if (results[0] is null)
            {
                Assert.Equal(PurchaseOrderStatus.Confirmed, order.Status);
                Assert.NotNull(order.ConfirmedAtUtc);
                Assert.Null(order.CancelledAtUtc);

                Assert.Equal(2, inventories.Count);
                Assert.Equal(
                    fixture.NewInventoryQuantity,
                    inventories.Single(inventory =>
                        inventory.ProductId == fixture.NewInventoryProductId).Quantity);
                var existingInventory = inventories.Single(inventory =>
                    inventory.ProductId == fixture.ExistingInventoryProductId);
                Assert.Equal(fixture.ExistingInventoryId, existingInventory.Id);
                Assert.Equal(
                    fixture.ExistingInventoryInitialQuantity +
                    fixture.ExistingInventoryImportQuantity,
                    existingInventory.Quantity);

                Assert.Equal(2, transactions.Count);
                Assert.Single(transactions, transaction =>
                    transaction.ProductId == fixture.NewInventoryProductId &&
                    transaction.Type == StockTransactionType.Import &&
                    transaction.Quantity == fixture.NewInventoryQuantity);
                Assert.Single(transactions, transaction =>
                    transaction.ProductId == fixture.ExistingInventoryProductId &&
                    transaction.Type == StockTransactionType.Import &&
                    transaction.Quantity == fixture.ExistingInventoryImportQuantity);
            }
            else
            {
                Assert.Equal(PurchaseOrderStatus.Cancelled, order.Status);
                Assert.Null(order.ConfirmedAtUtc);
                Assert.NotNull(order.CancelledAtUtc);

                var existingInventory = Assert.Single(inventories);
                Assert.Equal(
                    fixture.ExistingInventoryProductId,
                    existingInventory.ProductId);
                Assert.Equal(fixture.ExistingInventoryId, existingInventory.Id);
                Assert.Equal(
                    fixture.ExistingInventoryInitialQuantity,
                    existingInventory.Quantity);
                Assert.Empty(transactions);
            }
        }
        finally
        {
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task CreateAndDeactivateSupplierAsync_ConcurrentRequests_OnlyOneOperationSucceeds()
    {
        var fixture = await SeedSupplierRaceFixtureAsync();

        try
        {
            await using var creationDbContext = CreateDbContext();
            await using var deactivationDbContext = CreateDbContext();
            var purchaseOrderService = new PurchaseOrderService(
                creationDbContext,
                NullLogger<PurchaseOrderService>.Instance);
            var supplierService = new SupplierService(
                deactivationDbContext,
                NullLogger<SupplierService>.Instance);
            var request = new CreatePurchaseOrderRequest(
                fixture.SupplierId,
                [
                    new CreatePurchaseOrderItemRequest(
                        fixture.ProductId,
                        fixture.Quantity,
                        fixture.UnitPrice)
                ]);
            var startSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var creationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task;
                await purchaseOrderService.CreateAsync(request);
            });
            var deactivationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task;
                await supplierService.DeleteAsync(fixture.SupplierId);
            });

            startSignal.SetResult();
            var results = await Task.WhenAll(creationTask, deactivationTask);

            Assert.Single(results, exception => exception is null);

            await using var verificationDbContext = CreateDbContext();
            var supplier = await verificationDbContext.Suppliers
                .AsNoTracking()
                .SingleAsync(existingSupplier =>
                    existingSupplier.Id == fixture.SupplierId);
            var orders = await verificationDbContext.PurchaseOrders
                .AsNoTracking()
                .Include(order => order.Items)
                .Where(order => order.SupplierId == fixture.SupplierId)
                .ToListAsync();

            if (results[0] is null)
            {
                Assert.IsType<ConflictException>(results[1]);
                Assert.True(supplier.IsActive);

                var order = Assert.Single(orders);
                Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
                Assert.Equal(fixture.Quantity * fixture.UnitPrice, order.TotalAmount);
                Assert.Null(order.ConfirmedAtUtc);
                Assert.Null(order.CancelledAtUtc);

                var item = Assert.Single(order.Items);
                Assert.Equal(fixture.ProductId, item.ProductId);
                Assert.Equal(fixture.Quantity, item.Quantity);
                Assert.Equal(fixture.UnitPrice, item.UnitPrice);
                Assert.Equal(fixture.Quantity * fixture.UnitPrice, item.LineTotal);
            }
            else
            {
                Assert.IsType<NotFoundException>(results[0]);
                Assert.Null(results[1]);
                Assert.False(supplier.IsActive);
                Assert.Empty(orders);
            }
        }
        finally
        {
            await CleanupSupplierRaceFixtureAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task ConfirmAsync_ProductDeactivatedWhileWaitingForLock_RollsBackConfirmation()
    {
        var fixture = await SeedDraftOrderAsync();
        var deactivationInterceptor = new ProductDeactivationLockInterceptor();
        var confirmationInterceptor = new ProductConfirmationLockInterceptor();
        using var timeoutCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            await using var deactivationDbContext = CreateDbContext(deactivationInterceptor);
            await using var confirmationDbContext = CreateDbContext(confirmationInterceptor);
            var productService = new ProductService(
                deactivationDbContext,
                NullLogger<ProductService>.Instance);
            var purchaseOrderService = new PurchaseOrderService(
                confirmationDbContext,
                NullLogger<PurchaseOrderService>.Instance);

            var deactivationTask = CaptureExceptionAsync(() =>
                productService.DeleteAsync(
                    fixture.NewInventoryProductId,
                    timeoutCancellation.Token));
            await deactivationInterceptor.LockAcquired.WaitAsync(
                timeoutCancellation.Token);

            var confirmationTask = CaptureExceptionAsync(() =>
                purchaseOrderService.ConfirmAsync(
                    fixture.PurchaseOrderId,
                    timeoutCancellation.Token));
            await confirmationInterceptor.LockAttempted.WaitAsync(
                timeoutCancellation.Token);

            deactivationInterceptor.Release();
            var results = await Task.WhenAll(deactivationTask, confirmationTask);

            Assert.Null(results[0]);
            Assert.IsType<NotFoundException>(results[1]);

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.PurchaseOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.PurchaseOrderId);
            var products = await verificationDbContext.Products
                .AsNoTracking()
                .Where(product => fixture.ProductIds.Contains(product.Id))
                .ToListAsync();
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync();
            var transactionCount = await verificationDbContext.StockTransactions
                .CountAsync(transaction =>
                    transaction.ReferenceType == PurchaseOrderReferenceType &&
                    transaction.ReferenceId == fixture.PurchaseOrderId);

            Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
            Assert.Null(order.ConfirmedAtUtc);
            Assert.Null(order.CancelledAtUtc);
            Assert.False(products.Single(product =>
                product.Id == fixture.NewInventoryProductId).IsActive);
            Assert.True(products.Single(product =>
                product.Id == fixture.ExistingInventoryProductId).IsActive);

            var existingInventory = Assert.Single(inventories);
            Assert.Equal(
                fixture.ExistingInventoryProductId,
                existingInventory.ProductId);
            Assert.Equal(fixture.ExistingInventoryId, existingInventory.Id);
            Assert.Equal(
                fixture.ExistingInventoryInitialQuantity,
                existingInventory.Quantity);
            Assert.Equal(0, transactionCount);
        }
        finally
        {
            deactivationInterceptor.Release();
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task ConfirmAsync_OverlappingMultiItemOrders_LocksProductsDeterministicallyWithoutDeadlock()
    {
        var fixture = await SeedOverlappingOrdersAsync();
        var orderLockBarrier = new PurchaseOrderLockBarrierInterceptor(2);
        using var timeoutCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            await using var firstDbContext = CreateDbContext(orderLockBarrier);
            await using var secondDbContext = CreateDbContext(orderLockBarrier);
            var firstService = new PurchaseOrderService(
                firstDbContext,
                NullLogger<PurchaseOrderService>.Instance);
            var secondService = new PurchaseOrderService(
                secondDbContext,
                NullLogger<PurchaseOrderService>.Instance);

            var results = await Task.WhenAll(
                CaptureExceptionAsync(() =>
                    firstService.ConfirmAsync(
                        fixture.FirstPurchaseOrderId,
                        timeoutCancellation.Token)),
                CaptureExceptionAsync(() =>
                    secondService.ConfirmAsync(
                        fixture.SecondPurchaseOrderId,
                        timeoutCancellation.Token)));

            Assert.All(results, Assert.Null);

            await using var verificationDbContext = CreateDbContext();
            var orders = await verificationDbContext.PurchaseOrders
                .AsNoTracking()
                .Where(order => fixture.PurchaseOrderIds.Contains(order.Id))
                .ToListAsync();
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync();
            var transactions = await verificationDbContext.StockTransactions
                .AsNoTracking()
                .Where(transaction =>
                    transaction.ReferenceType == PurchaseOrderReferenceType &&
                    transaction.ReferenceId.HasValue &&
                    fixture.PurchaseOrderIds.Contains(transaction.ReferenceId.Value))
                .ToListAsync();

            Assert.Equal(2, orders.Count);
            Assert.All(orders, order =>
            {
                Assert.Equal(PurchaseOrderStatus.Confirmed, order.Status);
                Assert.NotNull(order.ConfirmedAtUtc);
                Assert.Null(order.CancelledAtUtc);
            });

            Assert.Equal(2, inventories.Count);
            Assert.Equal(
                fixture.FirstProductInitialQuantity +
                fixture.FirstOrderFirstProductQuantity +
                fixture.SecondOrderFirstProductQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.FirstProductId).Quantity);
            Assert.Equal(
                fixture.SecondProductInitialQuantity +
                fixture.FirstOrderSecondProductQuantity +
                fixture.SecondOrderSecondProductQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.SecondProductId).Quantity);

            Assert.Equal(4, transactions.Count);
            Assert.Equal(2, transactions.Count(transaction =>
                transaction.ReferenceId == fixture.FirstPurchaseOrderId));
            Assert.Equal(2, transactions.Count(transaction =>
                transaction.ReferenceId == fixture.SecondPurchaseOrderId));
            Assert.All(transactions, transaction =>
                Assert.Equal(StockTransactionType.Import, transaction.Type));
        }
        finally
        {
            orderLockBarrier.Release();
            await CleanupOverlappingOrdersAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task ConfirmAsync_MultipleItems_UsesSingleBatchedProductLockCommand()
    {
        var fixture = await SeedDraftOrderAsync();
        var commandInterceptor = new ProductLockCommandCountingInterceptor();

        try
        {
            await using (var confirmationDbContext = CreateDbContext(commandInterceptor))
            {
                var service = new PurchaseOrderService(
                    confirmationDbContext,
                    NullLogger<PurchaseOrderService>.Instance);

                var response = await service.ConfirmAsync(fixture.PurchaseOrderId);

                Assert.Equal(PurchaseOrderStatus.Confirmed, response.Status);
            }

            Assert.Equal(1, commandInterceptor.BatchedProductLockCommandCount);
            Assert.Equal(0, commandInterceptor.SingleProductLockCommandCount);
            Assert.Equal(
                fixture.ProductIds.Order().ToArray(),
                commandInterceptor.LockedProductIds);
        }
        finally
        {
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task ConfirmAsync_ConcurrentRequests_ImportsInventoryOnlyOnce()
    {
        var fixture = await SeedDraftOrderAsync();

        try
        {
            await using var firstDbContext = CreateDbContext();
            await using var secondDbContext = CreateDbContext();
            var firstService = new PurchaseOrderService(
                firstDbContext,
                NullLogger<PurchaseOrderService>.Instance);
            var secondService = new PurchaseOrderService(
                secondDbContext,
                NullLogger<PurchaseOrderService>.Instance);

            var results = await Task.WhenAll(
                CaptureExceptionAsync(() =>
                    firstService.ConfirmAsync(fixture.PurchaseOrderId)),
                CaptureExceptionAsync(() =>
                    secondService.ConfirmAsync(fixture.PurchaseOrderId)));

            Assert.Single(results, exception => exception is null);
            Assert.Single(results, exception => exception is ConflictException);

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.PurchaseOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.PurchaseOrderId);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync();
            var transactions = await verificationDbContext.StockTransactions
                .AsNoTracking()
                .Where(transaction =>
                    transaction.ReferenceType == PurchaseOrderReferenceType &&
                    transaction.ReferenceId == fixture.PurchaseOrderId)
                .ToListAsync();

            Assert.Equal(PurchaseOrderStatus.Confirmed, order.Status);
            Assert.NotNull(order.ConfirmedAtUtc);
            Assert.Null(order.CancelledAtUtc);

            Assert.Equal(2, inventories.Count);
            Assert.Equal(
                fixture.NewInventoryQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.NewInventoryProductId).Quantity);
            var existingInventory = inventories.Single(inventory =>
                inventory.ProductId == fixture.ExistingInventoryProductId);
            Assert.Equal(fixture.ExistingInventoryId, existingInventory.Id);
            Assert.Equal(
                fixture.ExistingInventoryInitialQuantity +
                fixture.ExistingInventoryImportQuantity,
                existingInventory.Quantity);

            Assert.Equal(2, transactions.Count);
            Assert.Single(transactions, transaction =>
                transaction.ProductId == fixture.NewInventoryProductId &&
                transaction.Type == StockTransactionType.Import &&
                transaction.Quantity == fixture.NewInventoryQuantity);
            Assert.Single(transactions, transaction =>
                transaction.ProductId == fixture.ExistingInventoryProductId &&
                transaction.Type == StockTransactionType.Import &&
                transaction.Quantity == fixture.ExistingInventoryImportQuantity);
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
                new PurchaseOrderConfirmationFailureInterceptor()))
            {
                var service = new PurchaseOrderService(
                    confirmationDbContext,
                    NullLogger<PurchaseOrderService>.Instance);

                var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    service.ConfirmAsync(fixture.PurchaseOrderId));

                Assert.Equal(
                    "Injected purchase order confirmation failure.",
                    exception.Message);
            }

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.PurchaseOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.PurchaseOrderId);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync();
            var transactionCount = await verificationDbContext.StockTransactions
                .CountAsync(transaction =>
                    transaction.ReferenceType == PurchaseOrderReferenceType &&
                    transaction.ReferenceId == fixture.PurchaseOrderId);

            Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
            Assert.Null(order.ConfirmedAtUtc);
            Assert.Null(order.CancelledAtUtc);

            var existingInventory = Assert.Single(inventories);
            Assert.Equal(
                fixture.ExistingInventoryProductId,
                existingInventory.ProductId);
            Assert.Equal(fixture.ExistingInventoryId, existingInventory.Id);
            Assert.Equal(
                fixture.ExistingInventoryInitialQuantity,
                existingInventory.Quantity);
            Assert.Equal(0, transactionCount);
        }
        finally
        {
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task CreateAsync_ConcurrentRequests_GeneratesUniqueOrderNumbers()
    {
        const int requestCount = 6;
        var fixture = await SeedConcurrentCreationFixtureAsync(requestCount);
        using var timeoutCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            var startSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var creationTasks = fixture.Entries
                .Select(async entry =>
                {
                    await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                    await using var creationDbContext = CreateDbContext();
                    var service = new PurchaseOrderService(
                        creationDbContext,
                        NullLogger<PurchaseOrderService>.Instance);

                    return await service.CreateAsync(
                        new CreatePurchaseOrderRequest(
                            entry.SupplierId,
                            [
                                new CreatePurchaseOrderItemRequest(
                                    entry.ProductId,
                                    entry.Quantity,
                                    entry.UnitPrice)
                            ]),
                        timeoutCancellation.Token);
                })
                .ToArray();

            startSignal.SetResult();
            var responses = await Task.WhenAll(creationTasks);

            Assert.Equal(requestCount, responses.Length);
            Assert.Equal(
                requestCount,
                responses.Select(response => response.Id).Distinct().Count());
            Assert.Equal(
                requestCount,
                responses.Select(response => response.OrderNumber).Distinct().Count());

            Assert.All(responses, response =>
            {
                Assert.Equal(PurchaseOrderStatus.Draft, response.Status);
                Assert.Null(response.ConfirmedAtUtc);
                Assert.Null(response.CancelledAtUtc);
                AssertPurchaseOrderNumberFormat(response.OrderNumber);
            });

            await using var verificationDbContext = CreateDbContext();
            var orders = await verificationDbContext.PurchaseOrders
                .AsNoTracking()
                .Include(order => order.Items)
                .Where(order => fixture.SupplierIds.Contains(order.SupplierId))
                .ToListAsync(timeoutCancellation.Token);
            var inventoryCount = await verificationDbContext.Inventory
                .CountAsync(
                    inventory => fixture.ProductIds.Contains(inventory.ProductId),
                    timeoutCancellation.Token);
            var transactionCount = await verificationDbContext.StockTransactions
                .CountAsync(
                    transaction => fixture.ProductIds.Contains(transaction.ProductId),
                    timeoutCancellation.Token);

            Assert.Equal(requestCount, orders.Count);
            Assert.Equal(
                requestCount,
                orders.Select(order => order.OrderNumber).Distinct().Count());
            Assert.Equal(
                responses.Select(response => response.Id).Order().ToArray(),
                orders.Select(order => order.Id).Order().ToArray());
            Assert.All(orders, order =>
            {
                Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
                Assert.Null(order.ConfirmedAtUtc);
                Assert.Null(order.CancelledAtUtc);
                AssertPurchaseOrderNumberFormat(order.OrderNumber);
                Assert.Single(order.Items);
            });
            Assert.Equal(0, inventoryCount);
            Assert.Equal(0, transactionCount);
            Assert.True(await HasUniquePurchaseOrderNumberIndexAsync(
                verificationDbContext,
                timeoutCancellation.Token));

            // CreateOrderNumber is private and GUID-backed, so the public CreateAsync
            // path cannot deterministically force a collision without adding a
            // production seam. This test instead proves concurrent generation,
            // persisted uniqueness, and the PostgreSQL unique-index safeguard.
        }
        finally
        {
            await CleanupConcurrentCreationFixtureAsync(fixture);
        }
    }

    private static void AssertPurchaseOrderNumberFormat(string orderNumber)
    {
        Assert.Equal(44, orderNumber.Length);
        Assert.StartsWith("PO-", orderNumber, StringComparison.Ordinal);
        Assert.Equal('-', orderNumber[11]);
        Assert.All(orderNumber[3..11], character => Assert.True(char.IsAsciiDigit(character)));
        Assert.True(Guid.TryParseExact(orderNumber[12..], "N", out _));
    }

    private static async Task<bool> HasUniquePurchaseOrderNumberIndexAsync(
        AppDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM pg_indexes
                WHERE schemaname = current_schema()
                  AND tablename = 'purchase_orders'
                  AND indexname = 'ux_purchase_orders_order_number'
                  AND indexdef ILIKE 'CREATE UNIQUE INDEX%'
            );
            """;

        return Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken));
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

    private static async Task<PurchaseOrderFixture> SeedDraftOrderAsync()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();

        var suffix = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Purchase order integration category {suffix}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = $"Purchase order integration unit {suffix}",
            Symbol = "poit",
            IsActive = true
        };
        var supplier = new Supplier
        {
            Id = Guid.NewGuid(),
            Name = $"Purchase order integration supplier {suffix}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var newInventoryProduct = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "new",
            now);
        var existingInventoryProduct = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "existing",
            now);
        var existingInventory = new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = existingInventoryProduct.Id,
            Quantity = 10.250m,
            UpdatedAtUtc = now
        };
        var purchaseOrder = new PurchaseOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"PO-IT-{suffix}",
            SupplierId = supplier.Id,
            Status = PurchaseOrderStatus.Draft,
            TotalAmount = 72.50m,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Items =
            [
                new PurchaseOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = newInventoryProduct.Id,
                    Quantity = 2.500m,
                    UnitPrice = 15.00m,
                    LineTotal = 37.50m
                },
                new PurchaseOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = existingInventoryProduct.Id,
                    Quantity = 3.500m,
                    UnitPrice = 10.00m,
                    LineTotal = 35.00m
                }
            ]
        };

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Suppliers.Add(supplier);
        dbContext.Products.AddRange(newInventoryProduct, existingInventoryProduct);
        dbContext.Inventory.Add(existingInventory);
        dbContext.PurchaseOrders.Add(purchaseOrder);
        await dbContext.SaveChangesAsync();

        return new PurchaseOrderFixture(
            purchaseOrder.Id,
            supplier.Id,
            category.Id,
            unit.Id,
            newInventoryProduct.Id,
            existingInventoryProduct.Id,
            existingInventory.Id,
            2.500m,
            existingInventory.Quantity,
            3.500m);
    }

    private static async Task<SupplierRaceFixture> SeedSupplierRaceFixtureAsync()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();

        var suffix = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Supplier race category {suffix}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = $"Supplier race unit {suffix}",
            Symbol = "srit",
            IsActive = true
        };
        var supplier = new Supplier
        {
            Id = Guid.NewGuid(),
            Name = $"Supplier race supplier {suffix}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var product = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "supplier-race",
            now);

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Suppliers.Add(supplier);
        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync();

        return new SupplierRaceFixture(
            supplier.Id,
            category.Id,
            unit.Id,
            product.Id,
            2.500m,
            15.00m);
    }

    private static async Task<ConcurrentCreationFixture> SeedConcurrentCreationFixtureAsync(
        int requestCount)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();

        var suffix = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Concurrent order number category {suffix}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = $"Concurrent order number unit {suffix}",
            Symbol = "conit",
            IsActive = true
        };
        var entries = Enumerable.Range(0, requestCount)
            .Select(index =>
            {
                var supplier = new Supplier
                {
                    Id = Guid.NewGuid(),
                    Name = $"Concurrent order number supplier {index} {suffix}",
                    IsActive = true,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };
                var product = CreateProduct(
                    category.Id,
                    unit.Id,
                    suffix,
                    $"concurrent-{index}",
                    now);

                return new ConcurrentCreationEntry(
                    supplier,
                    product,
                    1.000m + index,
                    10.00m + index);
            })
            .ToArray();

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Suppliers.AddRange(entries.Select(entry => entry.Supplier));
        dbContext.Products.AddRange(entries.Select(entry => entry.Product));
        await dbContext.SaveChangesAsync();

        return new ConcurrentCreationFixture(
            category.Id,
            unit.Id,
            entries.Select(entry => new ConcurrentCreationRequestEntry(
                entry.Supplier.Id,
                entry.Product.Id,
                entry.Quantity,
                entry.UnitPrice)).ToArray());
    }

    private static async Task<OverlappingOrdersFixture> SeedOverlappingOrdersAsync()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();

        var suffix = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Deterministic locking category {suffix}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = $"Deterministic locking unit {suffix}",
            Symbol = "dlit",
            IsActive = true
        };
        var supplier = new Supplier
        {
            Id = Guid.NewGuid(),
            Name = $"Deterministic locking supplier {suffix}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var firstProduct = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "deterministic-first",
            now);
        var secondProduct = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "deterministic-second",
            now);
        var firstInventory = new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = firstProduct.Id,
            Quantity = 10.000m,
            UpdatedAtUtc = now
        };
        var secondInventory = new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = secondProduct.Id,
            Quantity = 20.000m,
            UpdatedAtUtc = now
        };
        var firstOrder = new PurchaseOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"PO-DL-FIRST-{suffix}",
            SupplierId = supplier.Id,
            Status = PurchaseOrderStatus.Draft,
            TotalAmount = 50.00m,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Items =
            [
                new PurchaseOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = firstProduct.Id,
                    Quantity = 1.000m,
                    UnitPrice = 10.00m,
                    LineTotal = 10.00m
                },
                new PurchaseOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = secondProduct.Id,
                    Quantity = 2.000m,
                    UnitPrice = 20.00m,
                    LineTotal = 40.00m
                }
            ]
        };
        var secondOrder = new PurchaseOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"PO-DL-SECOND-{suffix}",
            SupplierId = supplier.Id,
            Status = PurchaseOrderStatus.Draft,
            TotalAmount = 100.00m,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Items =
            [
                new PurchaseOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = secondProduct.Id,
                    Quantity = 3.000m,
                    UnitPrice = 20.00m,
                    LineTotal = 60.00m
                },
                new PurchaseOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = firstProduct.Id,
                    Quantity = 4.000m,
                    UnitPrice = 10.00m,
                    LineTotal = 40.00m
                }
            ]
        };

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Suppliers.Add(supplier);
        dbContext.Products.AddRange(firstProduct, secondProduct);
        dbContext.Inventory.AddRange(firstInventory, secondInventory);
        dbContext.PurchaseOrders.AddRange(firstOrder, secondOrder);
        await dbContext.SaveChangesAsync();

        return new OverlappingOrdersFixture(
            firstOrder.Id,
            secondOrder.Id,
            supplier.Id,
            category.Id,
            unit.Id,
            firstProduct.Id,
            secondProduct.Id,
            firstInventory.Quantity,
            secondInventory.Quantity,
            1.000m,
            2.000m,
            4.000m,
            3.000m);
    }

    private static Product CreateProduct(
        Guid categoryId,
        Guid unitId,
        string suffix,
        string variant,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            CategoryId = categoryId,
            UnitId = unitId,
            Sku = $"PO-IT-{variant}-{suffix}",
            Name = $"Purchase order integration product {variant} {suffix}",
            CostPrice = 10,
            SellingPrice = 20,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

    private static async Task CleanupAsync(PurchaseOrderFixture fixture)
    {
        await using var dbContext = CreateDbContext();

        await dbContext.StockTransactions
            .Where(transaction =>
                transaction.ReferenceType == PurchaseOrderReferenceType &&
                transaction.ReferenceId == fixture.PurchaseOrderId)
            .ExecuteDeleteAsync();
        await dbContext.Inventory
            .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
            .ExecuteDeleteAsync();
        await dbContext.PurchaseOrderItems
            .Where(item => item.PurchaseOrderId == fixture.PurchaseOrderId)
            .ExecuteDeleteAsync();
        await dbContext.PurchaseOrders
            .Where(order => order.Id == fixture.PurchaseOrderId)
            .ExecuteDeleteAsync();
        await dbContext.Products
            .Where(product => fixture.ProductIds.Contains(product.Id))
            .ExecuteDeleteAsync();
        await dbContext.Suppliers
            .Where(supplier => supplier.Id == fixture.SupplierId)
            .ExecuteDeleteAsync();
        await dbContext.Categories
            .Where(category => category.Id == fixture.CategoryId)
            .ExecuteDeleteAsync();
        await dbContext.Units
            .Where(unit => unit.Id == fixture.UnitId)
            .ExecuteDeleteAsync();
    }

    private static async Task CleanupSupplierRaceFixtureAsync(
        SupplierRaceFixture fixture)
    {
        await using var dbContext = CreateDbContext();

        var purchaseOrderIds = await dbContext.PurchaseOrders
            .Where(order => order.SupplierId == fixture.SupplierId)
            .Select(order => order.Id)
            .ToArrayAsync();

        await dbContext.StockTransactions
            .Where(transaction =>
                transaction.ReferenceType == PurchaseOrderReferenceType &&
                transaction.ReferenceId.HasValue &&
                purchaseOrderIds.Contains(transaction.ReferenceId.Value))
            .ExecuteDeleteAsync();
        await dbContext.PurchaseOrderItems
            .Where(item => purchaseOrderIds.Contains(item.PurchaseOrderId))
            .ExecuteDeleteAsync();
        await dbContext.PurchaseOrders
            .Where(order => purchaseOrderIds.Contains(order.Id))
            .ExecuteDeleteAsync();
        await dbContext.Inventory
            .Where(inventory => inventory.ProductId == fixture.ProductId)
            .ExecuteDeleteAsync();
        await dbContext.Products
            .Where(product => product.Id == fixture.ProductId)
            .ExecuteDeleteAsync();
        await dbContext.Suppliers
            .Where(supplier => supplier.Id == fixture.SupplierId)
            .ExecuteDeleteAsync();
        await dbContext.Categories
            .Where(category => category.Id == fixture.CategoryId)
            .ExecuteDeleteAsync();
        await dbContext.Units
            .Where(unit => unit.Id == fixture.UnitId)
            .ExecuteDeleteAsync();
    }

    private static async Task CleanupConcurrentCreationFixtureAsync(
        ConcurrentCreationFixture fixture)
    {
        await using var dbContext = CreateDbContext();

        var purchaseOrderIds = await dbContext.PurchaseOrders
            .Where(order => fixture.SupplierIds.Contains(order.SupplierId))
            .Select(order => order.Id)
            .ToArrayAsync();

        await dbContext.StockTransactions
            .Where(transaction =>
                transaction.ReferenceType == PurchaseOrderReferenceType &&
                transaction.ReferenceId.HasValue &&
                purchaseOrderIds.Contains(transaction.ReferenceId.Value))
            .ExecuteDeleteAsync();
        await dbContext.Inventory
            .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
            .ExecuteDeleteAsync();
        await dbContext.PurchaseOrderItems
            .Where(item => purchaseOrderIds.Contains(item.PurchaseOrderId))
            .ExecuteDeleteAsync();
        await dbContext.PurchaseOrders
            .Where(order => purchaseOrderIds.Contains(order.Id))
            .ExecuteDeleteAsync();
        await dbContext.Products
            .Where(product => fixture.ProductIds.Contains(product.Id))
            .ExecuteDeleteAsync();
        await dbContext.Suppliers
            .Where(supplier => fixture.SupplierIds.Contains(supplier.Id))
            .ExecuteDeleteAsync();
        await dbContext.Categories
            .Where(category => category.Id == fixture.CategoryId)
            .ExecuteDeleteAsync();
        await dbContext.Units
            .Where(unit => unit.Id == fixture.UnitId)
            .ExecuteDeleteAsync();
    }

    private static async Task CleanupOverlappingOrdersAsync(
        OverlappingOrdersFixture fixture)
    {
        await using var dbContext = CreateDbContext();

        await dbContext.StockTransactions
            .Where(transaction =>
                transaction.ReferenceType == PurchaseOrderReferenceType &&
                transaction.ReferenceId.HasValue &&
                fixture.PurchaseOrderIds.Contains(transaction.ReferenceId.Value))
            .ExecuteDeleteAsync();
        await dbContext.Inventory
            .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
            .ExecuteDeleteAsync();
        await dbContext.PurchaseOrderItems
            .Where(item => fixture.PurchaseOrderIds.Contains(item.PurchaseOrderId))
            .ExecuteDeleteAsync();
        await dbContext.PurchaseOrders
            .Where(order => fixture.PurchaseOrderIds.Contains(order.Id))
            .ExecuteDeleteAsync();
        await dbContext.Products
            .Where(product => fixture.ProductIds.Contains(product.Id))
            .ExecuteDeleteAsync();
        await dbContext.Suppliers
            .Where(supplier => supplier.Id == fixture.SupplierId)
            .ExecuteDeleteAsync();
        await dbContext.Categories
            .Where(category => category.Id == fixture.CategoryId)
            .ExecuteDeleteAsync();
        await dbContext.Units
            .Where(unit => unit.Id == fixture.UnitId)
            .ExecuteDeleteAsync();
    }

    private sealed record ConcurrentCreationEntry(
        Supplier Supplier,
        Product Product,
        decimal Quantity,
        decimal UnitPrice);

    private sealed record ConcurrentCreationRequestEntry(
        Guid SupplierId,
        Guid ProductId,
        decimal Quantity,
        decimal UnitPrice);

    private sealed record ConcurrentCreationFixture(
        Guid CategoryId,
        Guid UnitId,
        ConcurrentCreationRequestEntry[] Entries)
    {
        public Guid[] SupplierIds =>
            Entries.Select(entry => entry.SupplierId).ToArray();

        public Guid[] ProductIds =>
            Entries.Select(entry => entry.ProductId).ToArray();
    }

    private sealed record OverlappingOrdersFixture(
        Guid FirstPurchaseOrderId,
        Guid SecondPurchaseOrderId,
        Guid SupplierId,
        Guid CategoryId,
        Guid UnitId,
        Guid FirstProductId,
        Guid SecondProductId,
        decimal FirstProductInitialQuantity,
        decimal SecondProductInitialQuantity,
        decimal FirstOrderFirstProductQuantity,
        decimal FirstOrderSecondProductQuantity,
        decimal SecondOrderFirstProductQuantity,
        decimal SecondOrderSecondProductQuantity)
    {
        public Guid[] PurchaseOrderIds =>
            [FirstPurchaseOrderId, SecondPurchaseOrderId];

        public Guid[] ProductIds =>
            [FirstProductId, SecondProductId];
    }

    private sealed record SupplierRaceFixture(
        Guid SupplierId,
        Guid CategoryId,
        Guid UnitId,
        Guid ProductId,
        decimal Quantity,
        decimal UnitPrice);

    private sealed record PurchaseOrderFixture(
        Guid PurchaseOrderId,
        Guid SupplierId,
        Guid CategoryId,
        Guid UnitId,
        Guid NewInventoryProductId,
        Guid ExistingInventoryProductId,
        Guid ExistingInventoryId,
        decimal NewInventoryQuantity,
        decimal ExistingInventoryInitialQuantity,
        decimal ExistingInventoryImportQuantity)
    {
        public Guid[] ProductIds =>
            [NewInventoryProductId, ExistingInventoryProductId];
    }

    private sealed class PurchaseOrderLockBarrierInterceptor(int participantCount) :
        DbCommandInterceptor
    {
        private readonly TaskCompletionSource releaseSignal = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private int arrivedParticipantCount;

        public void Release() => releaseSignal.TrySetResult();

        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            if (IsPurchaseOrderLockCommand(command.CommandText))
            {
                if (Interlocked.Increment(ref arrivedParticipantCount) == participantCount)
                {
                    releaseSignal.TrySetResult();
                }

                await releaseSignal.Task.WaitAsync(cancellationToken);
            }

            return await base.NonQueryExecutedAsync(
                command,
                eventData,
                result,
                cancellationToken);
        }
    }

    private static bool IsPurchaseOrderLockCommand(string commandText) =>
        commandText.Contains(
            "SELECT id FROM purchase_orders",
            StringComparison.OrdinalIgnoreCase) &&
        commandText.Contains("FOR UPDATE", StringComparison.OrdinalIgnoreCase);

    private sealed class ProductLockCommandCountingInterceptor : DbCommandInterceptor
    {
        public int BatchedProductLockCommandCount { get; private set; }

        public int SingleProductLockCommandCount { get; private set; }

        public Guid[] LockedProductIds { get; private set; } = [];

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (IsBatchedProductLockCommand(command.CommandText))
            {
                BatchedProductLockCommandCount++;
                LockedProductIds = command.Parameters
                    .Cast<DbParameter>()
                    .Select(parameter => parameter.Value)
                    .OfType<Guid[]>()
                    .Single()
                    .ToArray();
            }
            else if (IsSingleProductLockCommand(command.CommandText))
            {
                SingleProductLockCommandCount++;
            }

            return base.NonQueryExecutingAsync(
                command,
                eventData,
                result,
                cancellationToken);
        }
    }

    private sealed class ProductDeactivationLockInterceptor : DbCommandInterceptor
    {
        private readonly TaskCompletionSource lockAcquired = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource releaseSignal = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public Task LockAcquired => lockAcquired.Task;

        public void Release() => releaseSignal.TrySetResult();

        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            if (IsSingleProductLockCommand(command.CommandText))
            {
                lockAcquired.TrySetResult();
                await releaseSignal.Task.WaitAsync(cancellationToken);
            }

            return await base.NonQueryExecutedAsync(
                command,
                eventData,
                result,
                cancellationToken);
        }
    }

    private sealed class ProductConfirmationLockInterceptor : DbCommandInterceptor
    {
        private readonly TaskCompletionSource lockAttempted = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public Task LockAttempted => lockAttempted.Task;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (IsBatchedProductLockCommand(command.CommandText))
            {
                lockAttempted.TrySetResult();
            }

            return base.NonQueryExecutingAsync(
                command,
                eventData,
                result,
                cancellationToken);
        }
    }

    private static bool IsSingleProductLockCommand(string commandText) =>
        commandText.Contains(
            "SELECT id FROM products",
            StringComparison.OrdinalIgnoreCase) &&
        commandText.Contains("FOR UPDATE", StringComparison.OrdinalIgnoreCase) &&
        !commandText.Contains("ANY(", StringComparison.OrdinalIgnoreCase);

    private static bool IsBatchedProductLockCommand(string commandText) =>
        commandText.Contains(
            "SELECT id FROM products",
            StringComparison.OrdinalIgnoreCase) &&
        commandText.Contains("FOR UPDATE", StringComparison.OrdinalIgnoreCase) &&
        commandText.Contains("ANY(", StringComparison.OrdinalIgnoreCase);

    private sealed class PurchaseOrderConfirmationFailureInterceptor :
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
                    "Injected purchase order confirmation failure.");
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
