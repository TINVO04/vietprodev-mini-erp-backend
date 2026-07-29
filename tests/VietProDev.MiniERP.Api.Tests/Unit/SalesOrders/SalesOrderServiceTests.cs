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

    private static CreateSalesOrderRequest CreateRequest(
        Guid customerId,
        Guid productId,
        decimal quantity) =>
        new(customerId, [new CreateSalesOrderItemRequest(productId, quantity)]);

    private static SalesOrderService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<SalesOrderService>.Instance);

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
