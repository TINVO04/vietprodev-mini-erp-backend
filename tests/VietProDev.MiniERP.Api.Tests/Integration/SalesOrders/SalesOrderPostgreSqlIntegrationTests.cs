using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Customers;
using VietProDev.MiniERP.Api.Features.Products;
using VietProDev.MiniERP.Api.Features.SalesOrders;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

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

    [PostgreSqlFact]
    public async Task CreateAndDeactivateCustomerAsync_ConcurrentRequests_OnlyOneOperationSucceeds()
    {
        var fixture = await SeedCustomerRaceFixtureAsync();
        using var timeoutCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            await using var creationDbContext = CreateDbContext();
            await using var deactivationDbContext = CreateDbContext();
            var salesOrderService = new SalesOrderService(
                creationDbContext,
                NullLogger<SalesOrderService>.Instance);
            var customerService = new CustomerService(
                deactivationDbContext,
                NullLogger<CustomerService>.Instance);
            var request = new CreateSalesOrderRequest(
                fixture.CustomerId,
                [new CreateSalesOrderItemRequest(fixture.ProductId, fixture.Quantity)]);
            var startSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var creationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await salesOrderService.CreateAsync(request, timeoutCancellation.Token);
            });
            var deactivationTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await customerService.DeleteAsync(
                    fixture.CustomerId,
                    timeoutCancellation.Token);
            });

            startSignal.SetResult();
            var results = await Task.WhenAll(creationTask, deactivationTask);

            Assert.Single(results, exception => exception is null);

            await using var verificationDbContext = CreateDbContext();
            var customer = await verificationDbContext.Customers
                .AsNoTracking()
                .SingleAsync(existingCustomer =>
                    existingCustomer.Id == fixture.CustomerId,
                    timeoutCancellation.Token);
            var orders = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .Include(order => order.Items)
                .Where(order => order.CustomerId == fixture.CustomerId)
                .ToListAsync(timeoutCancellation.Token);

            if (results[0] is null)
            {
                Assert.IsType<ConflictException>(results[1]);
                Assert.True(customer.IsActive);

                var order = Assert.Single(orders);
                Assert.Equal(SalesOrderStatus.Draft, order.Status);
                Assert.Equal(fixture.Quantity * fixture.SellingPrice, order.TotalAmount);
                Assert.Null(order.ConfirmedAtUtc);
                Assert.Null(order.CancelledAtUtc);

                var item = Assert.Single(order.Items);
                Assert.Equal(fixture.ProductId, item.ProductId);
                Assert.Equal(fixture.Quantity, item.Quantity);
                Assert.Equal(fixture.SellingPrice, item.UnitPrice);
                Assert.Equal(fixture.Quantity * fixture.SellingPrice, item.LineTotal);
            }
            else
            {
                Assert.IsType<NotFoundException>(results[0]);
                Assert.Null(results[1]);
                Assert.False(customer.IsActive);
                Assert.Empty(orders);
            }
        }
        finally
        {
            await CleanupCustomerRaceFixtureAsync(fixture);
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
            var salesOrderService = new SalesOrderService(
                confirmationDbContext,
                NullLogger<SalesOrderService>.Instance);

            var deactivationTask = CaptureExceptionAsync(() =>
                productService.DeleteAsync(
                    fixture.FirstProductId,
                    timeoutCancellation.Token));
            await deactivationInterceptor.LockAcquired.WaitAsync(
                timeoutCancellation.Token);

            var confirmationTask = CaptureExceptionAsync(() =>
                salesOrderService.ConfirmAsync(
                    fixture.SalesOrderId,
                    timeoutCancellation.Token));
            await confirmationInterceptor.LockAttempted.WaitAsync(
                timeoutCancellation.Token);

            deactivationInterceptor.Release();
            var results = await Task.WhenAll(deactivationTask, confirmationTask);

            Assert.Null(results[0]);
            Assert.IsType<NotFoundException>(results[1]);

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.SalesOrderId,
                    timeoutCancellation.Token);
            var products = await verificationDbContext.Products
                .AsNoTracking()
                .Where(product => fixture.ProductIds.Contains(product.Id))
                .ToListAsync(timeoutCancellation.Token);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync(timeoutCancellation.Token);
            var transactionCount = await verificationDbContext.StockTransactions
                .CountAsync(transaction =>
                    transaction.ReferenceType == SalesOrderReferenceType &&
                    transaction.ReferenceId == fixture.SalesOrderId,
                    timeoutCancellation.Token);

            Assert.Equal(SalesOrderStatus.Draft, order.Status);
            Assert.Null(order.ConfirmedAtUtc);
            Assert.Null(order.CancelledAtUtc);
            Assert.False(products.Single(product =>
                product.Id == fixture.FirstProductId).IsActive);
            Assert.True(products.Single(product =>
                product.Id == fixture.SecondProductId).IsActive);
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
            deactivationInterceptor.Release();
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task ConfirmAsync_OverlappingMultiItemOrders_LocksProductsDeterministicallyWithoutDeadlock()
    {
        var fixture = await SeedOverlappingOrdersAsync();
        var orderLockBarrier = new SalesOrderLockBarrierInterceptor(2);
        using var timeoutCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            await using var firstDbContext = CreateDbContext(orderLockBarrier);
            await using var secondDbContext = CreateDbContext(orderLockBarrier);
            var firstService = new SalesOrderService(
                firstDbContext,
                NullLogger<SalesOrderService>.Instance);
            var secondService = new SalesOrderService(
                secondDbContext,
                NullLogger<SalesOrderService>.Instance);

            var results = await Task.WhenAll(
                CaptureExceptionAsync(() =>
                    firstService.ConfirmAsync(
                        fixture.FirstSalesOrderId,
                        timeoutCancellation.Token)),
                CaptureExceptionAsync(() =>
                    secondService.ConfirmAsync(
                        fixture.SecondSalesOrderId,
                        timeoutCancellation.Token)));

            Assert.All(results, Assert.Null);

            await using var verificationDbContext = CreateDbContext();
            var orders = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .Where(order => fixture.SalesOrderIds.Contains(order.Id))
                .ToListAsync(timeoutCancellation.Token);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync(timeoutCancellation.Token);
            var transactions = await verificationDbContext.StockTransactions
                .AsNoTracking()
                .Where(transaction =>
                    transaction.ReferenceType == SalesOrderReferenceType &&
                    transaction.ReferenceId.HasValue &&
                    fixture.SalesOrderIds.Contains(transaction.ReferenceId.Value))
                .ToListAsync(timeoutCancellation.Token);

            Assert.Equal(2, orders.Count);
            Assert.All(orders, order =>
            {
                Assert.Equal(SalesOrderStatus.Confirmed, order.Status);
                Assert.NotNull(order.ConfirmedAtUtc);
                Assert.Null(order.CancelledAtUtc);
            });

            Assert.Equal(2, inventories.Count);
            Assert.Equal(
                fixture.FirstProductInitialQuantity -
                fixture.FirstOrderFirstProductQuantity -
                fixture.SecondOrderFirstProductQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.FirstProductId).Quantity);
            Assert.Equal(
                fixture.SecondProductInitialQuantity -
                fixture.FirstOrderSecondProductQuantity -
                fixture.SecondOrderSecondProductQuantity,
                inventories.Single(inventory =>
                    inventory.ProductId == fixture.SecondProductId).Quantity);

            Assert.Equal(4, transactions.Count);
            Assert.Equal(2, transactions.Count(transaction =>
                transaction.ReferenceId == fixture.FirstSalesOrderId));
            Assert.Equal(2, transactions.Count(transaction =>
                transaction.ReferenceId == fixture.SecondSalesOrderId));
            Assert.All(transactions, transaction =>
                Assert.Equal(StockTransactionType.Export, transaction.Type));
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
                var service = new SalesOrderService(
                    confirmationDbContext,
                    NullLogger<SalesOrderService>.Instance);

                var response = await service.ConfirmAsync(fixture.SalesOrderId);

                Assert.Equal(SalesOrderStatus.Confirmed, response.Status);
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
                    var service = new SalesOrderService(
                        creationDbContext,
                        NullLogger<SalesOrderService>.Instance);

                    return await service.CreateAsync(
                        new CreateSalesOrderRequest(
                            entry.CustomerId,
                            [new CreateSalesOrderItemRequest(
                                entry.ProductId,
                                entry.Quantity)]),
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
                Assert.Equal(SalesOrderStatus.Draft, response.Status);
                Assert.Equal(PaymentStatus.Unpaid, response.PaymentStatus);
                Assert.Null(response.ConfirmedAtUtc);
                Assert.Null(response.CancelledAtUtc);
                AssertSalesOrderNumberFormat(response.OrderNumber);
            });

            await using var verificationDbContext = CreateDbContext();
            var orders = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .Include(order => order.Items)
                .Where(order => fixture.CustomerIds.Contains(order.CustomerId))
                .ToListAsync(timeoutCancellation.Token);
            var inventories = await verificationDbContext.Inventory
                .AsNoTracking()
                .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
                .ToListAsync(timeoutCancellation.Token);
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
                Assert.Equal(SalesOrderStatus.Draft, order.Status);
                Assert.Equal(PaymentStatus.Unpaid, order.PaymentStatus);
                Assert.Null(order.ConfirmedAtUtc);
                Assert.Null(order.CancelledAtUtc);
                AssertSalesOrderNumberFormat(order.OrderNumber);
                Assert.Single(order.Items);
            });
            Assert.Equal(requestCount, inventories.Count);
            Assert.All(inventories, inventory =>
                Assert.Equal(fixture.InitialInventoryQuantity, inventory.Quantity));
            Assert.Equal(0, transactionCount);
            Assert.True(await HasUniqueSalesOrderNumberIndexAsync(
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

    private static void AssertSalesOrderNumberFormat(string orderNumber)
    {
        Assert.Equal(44, orderNumber.Length);
        Assert.StartsWith("SO-", orderNumber, StringComparison.Ordinal);
        Assert.Equal('-', orderNumber[11]);
        Assert.All(orderNumber[3..11], character =>
            Assert.True(char.IsAsciiDigit(character)));
        Assert.True(Guid.TryParseExact(orderNumber[12..], "N", out _));
    }

    private static async Task<bool> HasUniqueSalesOrderNumberIndexAsync(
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
                  AND tablename = 'sales_orders'
                  AND indexname = 'ux_sales_orders_order_number'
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

    private static async Task<CustomerRaceFixture> SeedCustomerRaceFixtureAsync()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();

        var suffix = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Customer race category {suffix}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = $"Customer race unit {suffix}",
            Symbol = "crit",
            IsActive = true
        };
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Name = $"Customer race customer {suffix}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var product = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "customer-race",
            now,
            sellingPrice: 15.00m);
        var inventory = new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 10.000m,
            UpdatedAtUtc = now
        };

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Customers.Add(customer);
        dbContext.Products.Add(product);
        dbContext.Inventory.Add(inventory);
        await dbContext.SaveChangesAsync();

        return new CustomerRaceFixture(
            customer.Id,
            category.Id,
            unit.Id,
            product.Id,
            2.500m,
            product.SellingPrice);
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
            Name = $"Concurrent sales order number category {suffix}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = $"Concurrent sales order number unit {suffix}",
            Symbol = "cson",
            IsActive = true
        };
        var entries = Enumerable.Range(0, requestCount)
            .Select(index =>
            {
                var customer = new Customer
                {
                    Id = Guid.NewGuid(),
                    Name = $"Concurrent sales order number customer {index} {suffix}",
                    IsActive = true,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };
                var product = CreateProduct(
                    category.Id,
                    unit.Id,
                    suffix,
                    $"concurrent-{index}",
                    now,
                    sellingPrice: 10.00m + index);
                var inventory = new Inventory
                {
                    Id = Guid.NewGuid(),
                    ProductId = product.Id,
                    Quantity = 100.000m,
                    UpdatedAtUtc = now
                };

                return new ConcurrentCreationEntry(
                    customer,
                    product,
                    inventory,
                    1.000m + index);
            })
            .ToArray();

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Customers.AddRange(entries.Select(entry => entry.Customer));
        dbContext.Products.AddRange(entries.Select(entry => entry.Product));
        dbContext.Inventory.AddRange(entries.Select(entry => entry.Inventory));
        await dbContext.SaveChangesAsync();

        return new ConcurrentCreationFixture(
            category.Id,
            unit.Id,
            100.000m,
            entries.Select(entry => new ConcurrentCreationRequestEntry(
                entry.Customer.Id,
                entry.Product.Id,
                entry.Quantity)).ToArray());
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
            Name = $"Deterministic sales locking category {suffix}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = $"Deterministic sales locking unit {suffix}",
            Symbol = "dslt",
            IsActive = true
        };
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Name = $"Deterministic sales locking customer {suffix}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var firstProduct = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "deterministic-first",
            now,
            sellingPrice: 10.00m);
        var secondProduct = CreateProduct(
            category.Id,
            unit.Id,
            suffix,
            "deterministic-second",
            now,
            sellingPrice: 20.00m);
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
        var firstOrder = new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"SO-DL-FIRST-{suffix}",
            CustomerId = customer.Id,
            Status = SalesOrderStatus.Draft,
            PaymentStatus = PaymentStatus.Unpaid,
            TotalAmount = 50.00m,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Items =
            [
                new SalesOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = firstProduct.Id,
                    Quantity = 1.000m,
                    UnitPrice = 10.00m,
                    LineTotal = 10.00m
                },
                new SalesOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = secondProduct.Id,
                    Quantity = 2.000m,
                    UnitPrice = 20.00m,
                    LineTotal = 40.00m
                }
            ]
        };
        var secondOrder = new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"SO-DL-SECOND-{suffix}",
            CustomerId = customer.Id,
            Status = SalesOrderStatus.Draft,
            PaymentStatus = PaymentStatus.Unpaid,
            TotalAmount = 100.00m,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Items =
            [
                new SalesOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = secondProduct.Id,
                    Quantity = 3.000m,
                    UnitPrice = 20.00m,
                    LineTotal = 60.00m
                },
                new SalesOrderItem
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
        dbContext.Customers.Add(customer);
        dbContext.Products.AddRange(firstProduct, secondProduct);
        dbContext.Inventory.AddRange(firstInventory, secondInventory);
        dbContext.SalesOrders.AddRange(firstOrder, secondOrder);
        await dbContext.SaveChangesAsync();

        return new OverlappingOrdersFixture(
            firstOrder.Id,
            secondOrder.Id,
            customer.Id,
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

    private static async Task CleanupOverlappingOrdersAsync(
        OverlappingOrdersFixture fixture)
    {
        await using var dbContext = CreateDbContext();

        await dbContext.StockTransactions
            .Where(transaction =>
                transaction.ReferenceType == SalesOrderReferenceType &&
                transaction.ReferenceId.HasValue &&
                fixture.SalesOrderIds.Contains(transaction.ReferenceId.Value))
            .ExecuteDeleteAsync();
        await dbContext.SalesOrderItems
            .Where(item => fixture.SalesOrderIds.Contains(item.SalesOrderId))
            .ExecuteDeleteAsync();
        await dbContext.SalesOrders
            .Where(order => fixture.SalesOrderIds.Contains(order.Id))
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

    private static async Task CleanupConcurrentCreationFixtureAsync(
        ConcurrentCreationFixture fixture)
    {
        await using var dbContext = CreateDbContext();

        var salesOrderIds = await dbContext.SalesOrders
            .Where(order => fixture.CustomerIds.Contains(order.CustomerId))
            .Select(order => order.Id)
            .ToArrayAsync();

        await dbContext.StockTransactions
            .Where(transaction =>
                transaction.ReferenceType == SalesOrderReferenceType &&
                transaction.ReferenceId.HasValue &&
                salesOrderIds.Contains(transaction.ReferenceId.Value))
            .ExecuteDeleteAsync();
        await dbContext.SalesOrderItems
            .Where(item => salesOrderIds.Contains(item.SalesOrderId))
            .ExecuteDeleteAsync();
        await dbContext.SalesOrders
            .Where(order => salesOrderIds.Contains(order.Id))
            .ExecuteDeleteAsync();
        await dbContext.Inventory
            .Where(inventory => fixture.ProductIds.Contains(inventory.ProductId))
            .ExecuteDeleteAsync();
        await dbContext.Products
            .Where(product => fixture.ProductIds.Contains(product.Id))
            .ExecuteDeleteAsync();
        await dbContext.Customers
            .Where(customer => fixture.CustomerIds.Contains(customer.Id))
            .ExecuteDeleteAsync();
        await dbContext.Categories
            .Where(category => category.Id == fixture.CategoryId)
            .ExecuteDeleteAsync();
        await dbContext.Units
            .Where(unit => unit.Id == fixture.UnitId)
            .ExecuteDeleteAsync();
    }

    private static async Task CleanupCustomerRaceFixtureAsync(
        CustomerRaceFixture fixture)
    {
        await using var dbContext = CreateDbContext();

        var salesOrderIds = await dbContext.SalesOrders
            .Where(order => order.CustomerId == fixture.CustomerId)
            .Select(order => order.Id)
            .ToArrayAsync();

        await dbContext.StockTransactions
            .Where(transaction =>
                transaction.ReferenceType == SalesOrderReferenceType &&
                transaction.ReferenceId.HasValue &&
                salesOrderIds.Contains(transaction.ReferenceId.Value))
            .ExecuteDeleteAsync();
        await dbContext.SalesOrderItems
            .Where(item => salesOrderIds.Contains(item.SalesOrderId))
            .ExecuteDeleteAsync();
        await dbContext.SalesOrders
            .Where(order => salesOrderIds.Contains(order.Id))
            .ExecuteDeleteAsync();
        await dbContext.Inventory
            .Where(inventory => inventory.ProductId == fixture.ProductId)
            .ExecuteDeleteAsync();
        await dbContext.Products
            .Where(product => product.Id == fixture.ProductId)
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

    private sealed record ConcurrentCreationEntry(
        Customer Customer,
        Product Product,
        Inventory Inventory,
        decimal Quantity);

    private sealed record ConcurrentCreationRequestEntry(
        Guid CustomerId,
        Guid ProductId,
        decimal Quantity);

    private sealed record ConcurrentCreationFixture(
        Guid CategoryId,
        Guid UnitId,
        decimal InitialInventoryQuantity,
        ConcurrentCreationRequestEntry[] Entries)
    {
        public Guid[] CustomerIds =>
            Entries.Select(entry => entry.CustomerId).ToArray();

        public Guid[] ProductIds =>
            Entries.Select(entry => entry.ProductId).ToArray();
    }

    private sealed record OverlappingOrdersFixture(
        Guid FirstSalesOrderId,
        Guid SecondSalesOrderId,
        Guid CustomerId,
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
        public Guid[] SalesOrderIds =>
            [FirstSalesOrderId, SecondSalesOrderId];

        public Guid[] ProductIds =>
            [FirstProductId, SecondProductId];
    }

    private sealed record CustomerRaceFixture(
        Guid CustomerId,
        Guid CategoryId,
        Guid UnitId,
        Guid ProductId,
        decimal Quantity,
        decimal SellingPrice);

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

    private sealed class SalesOrderLockBarrierInterceptor(int participantCount) :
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
            if (IsSalesOrderLockCommand(command.CommandText))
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

    private static bool IsSalesOrderLockCommand(string commandText) =>
        commandText.Contains(
            "SELECT id FROM sales_orders",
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
