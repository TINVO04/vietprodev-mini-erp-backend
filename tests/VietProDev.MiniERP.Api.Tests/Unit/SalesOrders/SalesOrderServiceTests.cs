using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.SalesOrders;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class SalesOrderServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesDraftUnpaidOrderAndCalculatesTotals()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var firstProduct = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            sellingPrice: 1000.25m,
            inventoryQuantity: 10);
        var secondProduct = await SeedProductAsync(
            dbContext,
            "MOUSE-001",
            "Mouse",
            sellingPrice: 50.10m,
            inventoryQuantity: 10);
        var service = CreateService(dbContext);
        var request = new CreateSalesOrderRequest(
            customer.Id,
            [
                new CreateSalesOrderItemRequest(firstProduct.Id, 2),
                new CreateSalesOrderItemRequest(secondProduct.Id, 3.5m)
            ]);

        var result = await service.CreateAsync(request);

        Assert.Equal(SalesOrderStatus.Draft, result.Status);
        Assert.Equal(PaymentStatus.Unpaid, result.PaymentStatus);
        Assert.StartsWith("SO-", result.OrderNumber);
        Assert.Equal(customer.Id, result.CustomerId);
        Assert.Equal(customer.Name, result.CustomerName);
        Assert.Equal(2175.85m, result.TotalAmount);
        Assert.Equal(2, result.Items.Count);
        Assert.Contains(result.Items, item =>
            item.ProductId == firstProduct.Id
            && item.UnitPrice == 1000.25m
            && item.LineTotal == 2000.50m);
        Assert.Contains(result.Items, item =>
            item.ProductId == secondProduct.Id
            && item.UnitPrice == 50.10m
            && item.LineTotal == 175.35m);

        var persistedOrder = await dbContext.SalesOrders
            .Include(order => order.Items)
            .SingleAsync();
        Assert.Equal(SalesOrderStatus.Draft, persistedOrder.Status);
        Assert.Equal(PaymentStatus.Unpaid, persistedOrder.PaymentStatus);
        Assert.Equal(result.TotalAmount, persistedOrder.TotalAmount);
        Assert.Null(persistedOrder.ConfirmedAtUtc);
        Assert.Null(persistedOrder.CancelledAtUtc);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_SnapshotsSellingPrice()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            sellingPrice: 120.50m,
            inventoryQuantity: 10);
        var service = CreateService(dbContext);

        var result = await service.CreateAsync(CreateRequest(customer.Id, product.Id, 2));
        product.SellingPrice = 150;
        await dbContext.SaveChangesAsync();

        var responseItem = Assert.Single(result.Items);
        var persistedItem = await dbContext.SalesOrderItems.SingleAsync();
        Assert.Equal(120.50m, responseItem.UnitPrice);
        Assert.Equal(120.50m, persistedItem.UnitPrice);
        Assert.Equal(241m, persistedItem.LineTotal);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_DoesNotChangeInventoryOrCreateStockTransactions()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 25);
        var service = CreateService(dbContext);

        await service.CreateAsync(CreateRequest(customer.Id, product.Id, 2));

        Assert.Equal(
            25,
            (await dbContext.Inventory.SingleAsync(item => item.ProductId == product.Id)).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_MissingCustomer_ThrowsNotFoundAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 10);
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(Guid.NewGuid(), product.Id, 2)));

        Assert.StartsWith("Customer", exception.Message);
        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_InactiveCustomer_ThrowsNotFoundAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext, isActive: false);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 10);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(customer.Id, product.Id, 2)));

        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_MissingProduct_ThrowsNotFoundAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(customer.Id, Guid.NewGuid(), 2)));

        Assert.StartsWith("Products", exception.Message);
        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_InactiveProduct_ThrowsNotFoundAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            isActive: false,
            inventoryQuantity: 10);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(customer.Id, product.Id, 2)));

        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_MissingInventory_ThrowsConflictAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(CreateRequest(customer.Id, product.Id, 1)));

        Assert.Contains("Insufficient inventory", exception.Message, StringComparison.Ordinal);
        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_InsufficientInventory_ThrowsConflictAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 1.999m);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(CreateRequest(customer.Id, product.Id, 2)));

        Assert.Equal(1.999m, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_OneInsufficientItem_RejectsEntireOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var availableProduct = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 10);
        var insufficientProduct = await SeedProductAsync(
            dbContext,
            "MOUSE-001",
            "Mouse",
            inventoryQuantity: 1);
        var service = CreateService(dbContext);
        var request = new CreateSalesOrderRequest(
            customer.Id,
            [
                new CreateSalesOrderItemRequest(availableProduct.Id, 2),
                new CreateSalesOrderItemRequest(insufficientProduct.Id, 2)
            ]);

        await Assert.ThrowsAsync<ConflictException>(() => service.CreateAsync(request));

        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
        Assert.Equal(2, await dbContext.Inventory.CountAsync());
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_LineTotalExceedsDatabasePrecision_ThrowsValidationException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            sellingPrice: 9_999_999_999_999_999.99m,
            inventoryQuantity: 999_999_999_999_999.999m);
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            service.CreateAsync(CreateRequest(
                customer.Id,
                product.Id,
                999_999_999_999_999.999m)));

        Assert.Contains(exception.Errors, error =>
            error.ErrorMessage.Contains("Line total", StringComparison.Ordinal));
        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_TotalAmountExceedsDatabasePrecision_ThrowsValidationException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var firstProduct = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            sellingPrice: 6_000_000_000_000_000m,
            inventoryQuantity: 1);
        var secondProduct = await SeedProductAsync(
            dbContext,
            "MOUSE-001",
            "Mouse",
            sellingPrice: 6_000_000_000_000_000m,
            inventoryQuantity: 1);
        var service = CreateService(dbContext);
        var request = new CreateSalesOrderRequest(
            customer.Id,
            [
                new CreateSalesOrderItemRequest(firstProduct.Id, 1),
                new CreateSalesOrderItemRequest(secondProduct.Id, 1)
            ]);

        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            service.CreateAsync(request));

        Assert.Contains(exception.Errors, error =>
            error.ErrorMessage.Contains("total amount", StringComparison.Ordinal));
        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_FractionalLineTotal_RoundsToTwoDecimalPlacesAwayFromZero()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            sellingPrice: 1,
            inventoryQuantity: 2);
        var service = CreateService(dbContext);

        var result = await service.CreateAsync(
            CreateRequest(customer.Id, product.Id, 1.005m));

        Assert.Equal(1.01m, result.Items.Single().LineTotal);
        Assert.Equal(1.01m, result.TotalAmount);
    }

    [Fact]
    public async Task GetAllAsync_EmptyStore_ReturnsEmptyList()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var results = await service.GetAllAsync(new SalesOrderListQuery());

        Assert.Empty(results.Items);
        Assert.Equal(0, results.TotalItems);
        Assert.Equal(0, results.TotalPages);
    }

    [Fact]
    public async Task GetAllAsync_OrdersByOrderedTimeAndIdDescending()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var earlierOrder = CreateOrder(customer, product, DateTimeOffset.UtcNow.AddDays(-1));
        var laterTime = DateTimeOffset.UtcNow;
        var lowerIdOrder = CreateOrder(
            customer,
            product,
            laterTime,
            Guid.Parse("10000000-0000-0000-0000-000000000000"));
        var higherIdOrder = CreateOrder(
            customer,
            product,
            laterTime,
            Guid.Parse("20000000-0000-0000-0000-000000000000"));
        dbContext.SalesOrders.AddRange(earlierOrder, lowerIdOrder, higherIdOrder);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var results = await service.GetAllAsync(new SalesOrderListQuery());

        Assert.Equal(
            [higherIdOrder.Id, lowerIdOrder.Id, earlierOrder.Id],
            results.Items.Select(order => order.Id).ToArray());
        Assert.All(results.Items, order => Assert.Equal(customer.Name, order.CustomerName));
        Assert.All(results.Items, order => Assert.Equal(PaymentStatus.Unpaid, order.PaymentStatus));
        Assert.All(results.Items, order => Assert.Single(order.Items));
    }

    [Fact]
    public async Task GetAllAsync_ReadOnlyQuery_DoesNotTrackOrders()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        dbContext.SalesOrders.Add(CreateOrder(customer, product, DateTimeOffset.UtcNow));
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();
        var service = CreateService(dbContext);

        var results = await service.GetAllAsync(new SalesOrderListQuery());

        Assert.Single(results.Items);
        Assert.Empty(dbContext.ChangeTracker.Entries<SalesOrder>());
        Assert.Empty(dbContext.ChangeTracker.Entries<SalesOrderItem>());
    }

    [Fact]
    public async Task GetByIdAsync_ExistingOrder_ReturnsCustomerAndOrderedProductDetails()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var laterProduct = await SeedProductAsync(dbContext, "Z-001", "Zeta Product");
        var earlierProduct = await SeedProductAsync(dbContext, "A-001", "Alpha Product");
        var order = CreateOrder(customer, laterProduct, DateTimeOffset.UtcNow);
        order.Items.Add(new SalesOrderItem
        {
            Id = Guid.NewGuid(),
            ProductId = earlierProduct.Id,
            Quantity = 1,
            UnitPrice = 25,
            LineTotal = 25
        });
        order.TotalAmount += 25;
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();
        var service = CreateService(dbContext);

        var result = await service.GetByIdAsync(order.Id);

        Assert.Equal(order.Id, result.Id);
        Assert.Equal(customer.Name, result.CustomerName);
        Assert.Equal(PaymentStatus.Unpaid, result.PaymentStatus);
        Assert.Equal(
            [earlierProduct.Id, laterProduct.Id],
            result.Items.Select(item => item.ProductId).ToArray());
        Assert.Equal("Alpha Product", result.Items[0].ProductName);
        Assert.Equal("A-001", result.Items[0].ProductSku);
        Assert.Empty(dbContext.ChangeTracker.Entries<SalesOrder>());
        Assert.Empty(dbContext.ChangeTracker.Entries<SalesOrderItem>());
    }

    [Fact]
    public async Task GetByIdAsync_MissingOrder_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByIdAsync(Guid.NewGuid()));

        Assert.StartsWith("Sales order", exception.Message);
    }

    [Fact]
    public async Task ConfirmAsync_DraftOrder_ExportsInventoryAndCreatesReferencedTransaction()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 5);
        var order = CreateOrder(customer, product, DateTimeOffset.UtcNow.AddMinutes(-1));
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var updatedAtUtcBeforeConfirmation = order.UpdatedAtUtc;
        var service = CreateService(dbContext);

        var result = await service.ConfirmAsync(order.Id);

        Assert.Equal(SalesOrderStatus.Confirmed, result.Status);
        Assert.NotNull(result.ConfirmedAtUtc);
        Assert.Null(result.CancelledAtUtc);
        Assert.True(result.UpdatedAtUtc >= updatedAtUtcBeforeConfirmation);
        Assert.Equal(3, (await dbContext.Inventory.SingleAsync()).Quantity);
        var transaction = await dbContext.StockTransactions.SingleAsync();
        Assert.Equal(StockTransactionType.Export, transaction.Type);
        Assert.Equal(2, transaction.Quantity);
        Assert.Equal("SALES_ORDER", transaction.ReferenceType);
        Assert.Equal(order.Id, transaction.ReferenceId);
        Assert.Contains(order.OrderNumber, transaction.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfirmAsync_MultipleItems_ExportsEveryInventoryAndCreatesTransactionPerItem()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var firstProduct = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 5);
        var secondProduct = await SeedProductAsync(
            dbContext,
            "MOUSE-001",
            "Mouse",
            inventoryQuantity: 8);
        var order = CreateOrder(customer, firstProduct, DateTimeOffset.UtcNow);
        order.Items.Add(new SalesOrderItem
        {
            Id = Guid.NewGuid(),
            ProductId = secondProduct.Id,
            Quantity = 3,
            UnitPrice = 10,
            LineTotal = 30
        });
        order.TotalAmount += 30;
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.ConfirmAsync(order.Id);

        var inventoryByProductId = await dbContext.Inventory.ToDictionaryAsync(
            inventory => inventory.ProductId,
            inventory => inventory.Quantity);
        Assert.Equal(3, inventoryByProductId[firstProduct.Id]);
        Assert.Equal(5, inventoryByProductId[secondProduct.Id]);
        Assert.Equal(2, result.Items.Count);
        var transactions = await dbContext.StockTransactions
            .OrderBy(transaction => transaction.ProductId)
            .ToListAsync();
        Assert.Equal(2, transactions.Count);
        Assert.All(transactions, transaction =>
        {
            Assert.Equal(StockTransactionType.Export, transaction.Type);
            Assert.Equal("SALES_ORDER", transaction.ReferenceType);
            Assert.Equal(order.Id, transaction.ReferenceId);
        });
    }

    [Fact]
    public async Task ConfirmAsync_MissingOrder_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            service.ConfirmAsync(Guid.NewGuid()));

        Assert.StartsWith("Sales order", exception.Message);
    }

    [Theory]
    [InlineData(SalesOrderStatus.Confirmed)]
    [InlineData(SalesOrderStatus.Cancelled)]
    public async Task ConfirmAsync_NonDraftOrder_ThrowsConflictWithoutExportingAgain(
        SalesOrderStatus status)
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 5);
        var order = CreateOrder(customer, product, DateTimeOffset.UtcNow);
        order.Status = status;
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() => service.ConfirmAsync(order.Id));

        Assert.Equal(5, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConfirmAsync_InactiveProduct_ThrowsNotFoundWithoutChangingOrderOrInventory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            isActive: false,
            inventoryQuantity: 5);
        var order = CreateOrder(customer, product, DateTimeOffset.UtcNow);
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() => service.ConfirmAsync(order.Id));

        Assert.Equal(SalesOrderStatus.Draft, order.Status);
        Assert.Null(order.ConfirmedAtUtc);
        Assert.Equal(5, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConfirmAsync_MissingInventory_ThrowsConflictWithoutChangingOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var order = CreateOrder(customer, product, DateTimeOffset.UtcNow);
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.ConfirmAsync(order.Id));

        Assert.Contains("Insufficient inventory", exception.Message, StringComparison.Ordinal);
        Assert.Equal(SalesOrderStatus.Draft, order.Status);
        Assert.Null(order.ConfirmedAtUtc);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConfirmAsync_InsufficientInventory_ThrowsConflictWithoutChangingInventory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 1.999m);
        var order = CreateOrder(customer, product, DateTimeOffset.UtcNow);
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() => service.ConfirmAsync(order.Id));

        Assert.Equal(SalesOrderStatus.Draft, order.Status);
        Assert.Equal(1.999m, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConfirmAsync_OneInsufficientItem_DoesNotPartiallyExportOtherInventory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var availableProduct = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 10);
        var insufficientProduct = await SeedProductAsync(
            dbContext,
            "MOUSE-001",
            "Mouse",
            inventoryQuantity: 1);
        var order = CreateOrder(customer, availableProduct, DateTimeOffset.UtcNow);
        order.Items.Add(new SalesOrderItem
        {
            Id = Guid.NewGuid(),
            ProductId = insufficientProduct.Id,
            Quantity = 2,
            UnitPrice = 10,
            LineTotal = 20
        });
        order.TotalAmount += 20;
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() => service.ConfirmAsync(order.Id));

        var inventoryByProductId = await dbContext.Inventory.ToDictionaryAsync(
            inventory => inventory.ProductId,
            inventory => inventory.Quantity);
        Assert.Equal(10, inventoryByProductId[availableProduct.Id]);
        Assert.Equal(1, inventoryByProductId[insufficientProduct.Id]);
        Assert.Equal(SalesOrderStatus.Draft, order.Status);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConfirmAsync_RepeatedConfirmation_DoesNotDoubleExport()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 5);
        var order = CreateOrder(customer, product, DateTimeOffset.UtcNow);
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await service.ConfirmAsync(order.Id);
        await Assert.ThrowsAsync<ConflictException>(() => service.ConfirmAsync(order.Id));

        Assert.Equal(3, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Single(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CancelAsync_DraftOrder_CancelsWithoutChangingInventoryOrTransactions()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 5);
        var order = CreateOrder(customer, product, DateTimeOffset.UtcNow.AddMinutes(-1));
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var updatedAtUtcBeforeCancellation = order.UpdatedAtUtc;
        var service = CreateService(dbContext);

        var result = await service.CancelAsync(order.Id);

        Assert.Equal(SalesOrderStatus.Cancelled, result.Status);
        Assert.NotNull(result.CancelledAtUtc);
        Assert.Null(result.ConfirmedAtUtc);
        Assert.True(result.UpdatedAtUtc >= updatedAtUtcBeforeCancellation);
        Assert.Equal(customer.Name, result.CustomerName);
        Assert.Single(result.Items);
        Assert.Equal(product.Id, result.Items[0].ProductId);
        Assert.Equal(5, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CancelAsync_MissingOrder_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CancelAsync(Guid.NewGuid()));

        Assert.StartsWith("Sales order", exception.Message);
    }

    [Theory]
    [InlineData(SalesOrderStatus.Confirmed)]
    [InlineData(SalesOrderStatus.Cancelled)]
    public async Task CancelAsync_NonDraftOrder_ThrowsConflictWithoutChangingInventoryOrTransactions(
        SalesOrderStatus status)
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            inventoryQuantity: 5);
        var order = CreateOrder(customer, product, DateTimeOffset.UtcNow);
        order.Status = status;
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() => service.CancelAsync(order.Id));

        Assert.Equal(status, order.Status);
        Assert.Null(order.CancelledAtUtc);
        Assert.Equal(5, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CancelAsync_DraftOrderWithInactiveProduct_CancelsWithoutChangingInventory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            isActive: false,
            inventoryQuantity: 5);
        var order = CreateOrder(customer, product, DateTimeOffset.UtcNow);
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.CancelAsync(order.Id);

        Assert.Equal(SalesOrderStatus.Cancelled, result.Status);
        Assert.Equal(product.Name, result.Items.Single().ProductName);
        Assert.Equal(5, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task GetAllAsync_StatusAndInclusiveDateRangeFiltersBeforePagination()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var fromDate = DateTimeOffset.UtcNow.AddDays(-2);
        var toDate = DateTimeOffset.UtcNow.AddDays(-1);
        var expected = CreateOrder(customer, product, fromDate);
        expected.Status = SalesOrderStatus.Confirmed;
        var outsideRange = CreateOrder(customer, product, fromDate.AddTicks(-1));
        outsideRange.Status = SalesOrderStatus.Confirmed;
        var wrongStatus = CreateOrder(customer, product, toDate);
        dbContext.SalesOrders.AddRange(expected, outsideRange, wrongStatus);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.GetAllAsync(new SalesOrderListQuery(
            Status: SalesOrderStatus.Confirmed,
            FromDate: fromDate,
            ToDate: toDate,
            Page: 1,
            Limit: 1));

        Assert.Equal([expected.Id], result.Items.Select(order => order.Id));
        Assert.Equal(1, result.TotalItems);
        Assert.Equal(1, result.TotalPages);
        Assert.False(result.HasNextPage);
    }

    [Fact]
    public async Task GetAllAsync_PageBeyondFilteredResult_ReturnsEmptyItemsWithMetadata()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customer = await SeedCustomerAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        dbContext.SalesOrders.Add(CreateOrder(customer, product, DateTimeOffset.UtcNow));
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.GetAllAsync(new SalesOrderListQuery(Page: 2, Limit: 1));

        Assert.Empty(result.Items);
        Assert.Equal(1, result.TotalItems);
        Assert.Equal(1, result.TotalPages);
        Assert.True(result.HasPreviousPage);
        Assert.False(result.HasNextPage);
    }

    private static CreateSalesOrderRequest CreateRequest(
        Guid customerId,
        Guid productId,
        decimal quantity) =>
        new(customerId, [new CreateSalesOrderItemRequest(productId, quantity)]);

    private static SalesOrderService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<SalesOrderService>.Instance);

    private static SalesOrder CreateOrder(
        Customer customer,
        Product product,
        DateTimeOffset orderedAtUtc,
        Guid? id = null)
    {
        var order = new SalesOrder
        {
            Id = id ?? Guid.NewGuid(),
            OrderNumber = $"SO-{Guid.NewGuid():N}",
            CustomerId = customer.Id,
            Status = SalesOrderStatus.Draft,
            PaymentStatus = PaymentStatus.Unpaid,
            TotalAmount = 20,
            OrderedAtUtc = orderedAtUtc,
            CreatedAtUtc = orderedAtUtc,
            UpdatedAtUtc = orderedAtUtc
        };
        order.Items.Add(new SalesOrderItem
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 2,
            UnitPrice = 10,
            LineTotal = 20
        });

        return order;
    }

    private static async Task<Customer> SeedCustomerAsync(
        AppDbContext dbContext,
        bool isActive = true)
    {
        var now = DateTimeOffset.UtcNow;
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Name = "VietPro Customer",
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Customers.Add(customer);
        await dbContext.SaveChangesAsync();
        return customer;
    }

    private static async Task<Product> SeedProductAsync(
        AppDbContext dbContext,
        string sku,
        string name,
        decimal sellingPrice = 120,
        bool isActive = true,
        decimal? inventoryQuantity = null)
    {
        var now = DateTimeOffset.UtcNow;
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = name,
            Sku = sku,
            CostPrice = 100,
            SellingPrice = sellingPrice,
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            CategoryId = Guid.NewGuid(),
            UnitId = Guid.NewGuid()
        };

        dbContext.Products.Add(product);
        if (inventoryQuantity.HasValue)
        {
            dbContext.Inventory.Add(new Inventory
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Quantity = inventoryQuantity.Value,
                UpdatedAtUtc = now
            });
        }

        await dbContext.SaveChangesAsync();
        return product;
    }
}
