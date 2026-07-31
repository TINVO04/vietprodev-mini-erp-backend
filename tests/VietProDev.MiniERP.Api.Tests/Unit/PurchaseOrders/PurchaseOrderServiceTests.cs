using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.PurchaseOrders;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class PurchaseOrderServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesDraftOrderAndCalculatesTotals()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var firstProduct = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var secondProduct = await SeedProductAsync(dbContext, "MOUSE-001", "Mouse");
        var service = CreateService(dbContext);
        var request = new CreatePurchaseOrderRequest(
            supplier.Id,
            [
                new CreatePurchaseOrderItemRequest(firstProduct.Id, 2, 1000.25m),
                new CreatePurchaseOrderItemRequest(secondProduct.Id, 3.5m, 50.10m)
            ]);

        var result = await service.CreateAsync(request);

        Assert.Equal(PurchaseOrderStatus.Draft, result.Status);
        Assert.StartsWith("PO-", result.OrderNumber);
        Assert.Equal(supplier.Id, result.SupplierId);
        Assert.Equal(supplier.Name, result.SupplierName);
        Assert.Equal(2175.85m, result.TotalAmount);
        Assert.Equal(2, result.Items.Count);
        Assert.Contains(result.Items, item =>
            item.ProductId == firstProduct.Id && item.LineTotal == 2000.50m);
        Assert.Contains(result.Items, item =>
            item.ProductId == secondProduct.Id && item.LineTotal == 175.35m);

        var persistedOrder = await dbContext.PurchaseOrders
            .Include(order => order.Items)
            .SingleAsync();
        Assert.Equal(PurchaseOrderStatus.Draft, persistedOrder.Status);
        Assert.Equal(result.TotalAmount, persistedOrder.TotalAmount);
        Assert.Null(persistedOrder.ConfirmedAtUtc);
        Assert.Null(persistedOrder.CancelledAtUtc);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_DoesNotChangeInventoryOrCreateStockTransactions()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        dbContext.Inventory.Add(new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 25,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await service.CreateAsync(CreateRequest(supplier.Id, product.Id));

        Assert.Equal(
            25,
            (await dbContext.Inventory.SingleAsync(item => item.ProductId == product.Id)).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_MissingSupplier_ThrowsNotFoundAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(Guid.NewGuid(), product.Id)));

        Assert.StartsWith("Supplier", exception.Message);
        Assert.Empty(await dbContext.PurchaseOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_InactiveSupplier_ThrowsNotFoundAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext, isActive: false);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(supplier.Id, product.Id)));

        Assert.Empty(await dbContext.PurchaseOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_MissingProduct_ThrowsNotFoundAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(supplier.Id, Guid.NewGuid())));

        Assert.StartsWith("Products", exception.Message);
        Assert.Empty(await dbContext.PurchaseOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_InactiveProduct_ThrowsNotFoundAndDoesNotCreateOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(
            dbContext,
            "LAPTOP-001",
            "Laptop",
            isActive: false);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(supplier.Id, product.Id)));

        Assert.Empty(await dbContext.PurchaseOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_LineTotalExceedsDatabasePrecision_ThrowsValidationException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var service = CreateService(dbContext);
        var request = new CreatePurchaseOrderRequest(
            supplier.Id,
            [
                new CreatePurchaseOrderItemRequest(
                    product.Id,
                    999_999_999_999_999.999m,
                    9_999_999_999_999_999.99m)
            ]);

        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            service.CreateAsync(request));

        Assert.Contains(exception.Errors, error =>
            error.ErrorMessage.Contains("Line total", StringComparison.Ordinal));
        Assert.Empty(await dbContext.PurchaseOrders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_TotalAmountExceedsDatabasePrecision_ThrowsValidationException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var firstProduct = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var secondProduct = await SeedProductAsync(dbContext, "MOUSE-001", "Mouse");
        var service = CreateService(dbContext);
        var request = new CreatePurchaseOrderRequest(
            supplier.Id,
            [
                new CreatePurchaseOrderItemRequest(firstProduct.Id, 1, 6_000_000_000_000_000m),
                new CreatePurchaseOrderItemRequest(secondProduct.Id, 1, 6_000_000_000_000_000m)
            ]);

        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            service.CreateAsync(request));

        Assert.Contains(exception.Errors, error =>
            error.ErrorMessage.Contains("total amount", StringComparison.Ordinal));
        Assert.Empty(await dbContext.PurchaseOrders.ToListAsync());
    }

    [Fact]
    public async Task GetAllAsync_OrdersByOrderedTimeAndIdDescending()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var earlierOrder = CreateOrder(supplier, product, DateTimeOffset.UtcNow.AddDays(-1));
        var laterTime = DateTimeOffset.UtcNow;
        var lowerIdOrder = CreateOrder(
            supplier,
            product,
            laterTime,
            Guid.Parse("10000000-0000-0000-0000-000000000000"));
        var higherIdOrder = CreateOrder(
            supplier,
            product,
            laterTime,
            Guid.Parse("20000000-0000-0000-0000-000000000000"));
        dbContext.PurchaseOrders.AddRange(earlierOrder, lowerIdOrder, higherIdOrder);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var results = await service.GetAllAsync(new PurchaseOrderListQuery());

        Assert.Equal(
            [higherIdOrder.Id, lowerIdOrder.Id, earlierOrder.Id],
            results.Items.Select(order => order.Id).ToArray());
        Assert.All(results.Items, order => Assert.Equal(supplier.Name, order.SupplierName));
        Assert.All(results.Items, order => Assert.Single(order.Items));
    }

    [Fact]
    public async Task GetAllAsync_ReadOnlyQuery_DoesNotTrackOrders()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        dbContext.PurchaseOrders.Add(CreateOrder(supplier, product, DateTimeOffset.UtcNow));
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();
        var service = CreateService(dbContext);

        var results = await service.GetAllAsync(new PurchaseOrderListQuery());

        Assert.Single(results.Items);
        Assert.Empty(dbContext.ChangeTracker.Entries<PurchaseOrder>());
        Assert.Empty(dbContext.ChangeTracker.Entries<PurchaseOrderItem>());
    }

    [Fact]
    public async Task GetByIdAsync_ExistingOrder_ReturnsSupplierAndProductDetails()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var order = CreateOrder(supplier, product, DateTimeOffset.UtcNow);
        dbContext.PurchaseOrders.Add(order);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();
        var service = CreateService(dbContext);

        var result = await service.GetByIdAsync(order.Id);

        Assert.Equal(order.Id, result.Id);
        Assert.Equal(supplier.Name, result.SupplierName);
        var item = Assert.Single(result.Items);
        Assert.Equal(product.Name, item.ProductName);
        Assert.Equal(product.Sku, item.ProductSku);
        Assert.Empty(dbContext.ChangeTracker.Entries<PurchaseOrder>());
        Assert.Empty(dbContext.ChangeTracker.Entries<PurchaseOrderItem>());
    }

    [Fact]
    public async Task GetByIdAsync_MissingOrder_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByIdAsync(Guid.NewGuid()));

        Assert.StartsWith("Purchase order", exception.Message);
    }

    [Fact]
    public async Task ConfirmAsync_DraftOrder_ImportsInventoryAndCreatesReferencedTransaction()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var order = CreateOrder(supplier, product, DateTimeOffset.UtcNow);
        dbContext.PurchaseOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.ConfirmAsync(order.Id);

        Assert.Equal(PurchaseOrderStatus.Confirmed, result.Status);
        Assert.NotNull(result.ConfirmedAtUtc);
        Assert.Equal(2, (await dbContext.Inventory.SingleAsync()).Quantity);
        var transaction = await dbContext.StockTransactions.SingleAsync();
        Assert.Equal(StockTransactionType.Import, transaction.Type);
        Assert.Equal(2, transaction.Quantity);
        Assert.Equal("PURCHASE_ORDER", transaction.ReferenceType);
        Assert.Equal(order.Id, transaction.ReferenceId);
        Assert.Contains(order.OrderNumber, transaction.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfirmAsync_OrderWithExistingInventory_AddsQuantity()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var order = CreateOrder(supplier, product, DateTimeOffset.UtcNow);
        dbContext.PurchaseOrders.Add(order);
        dbContext.Inventory.Add(new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 5,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await service.ConfirmAsync(order.Id);

        Assert.Equal(7, (await dbContext.Inventory.SingleAsync()).Quantity);
    }

    [Theory]
    [InlineData(PurchaseOrderStatus.Confirmed)]
    [InlineData(PurchaseOrderStatus.Cancelled)]
    public async Task ConfirmAsync_NonDraftOrder_ThrowsConflictWithoutChangingInventory(
        PurchaseOrderStatus status)
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var order = CreateOrder(supplier, product, DateTimeOffset.UtcNow);
        order.Status = status;
        dbContext.PurchaseOrders.Add(order);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() => service.ConfirmAsync(order.Id));

        Assert.Empty(await dbContext.Inventory.ToListAsync());
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConfirmAsync_MissingOrder_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.ConfirmAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task ConfirmAsync_InactiveProduct_ThrowsNotFoundWithoutChangingInventory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var order = CreateOrder(supplier, product, DateTimeOffset.UtcNow);
        dbContext.PurchaseOrders.Add(order);
        await dbContext.SaveChangesAsync();
        product.IsActive = false;
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() => service.ConfirmAsync(order.Id));

        Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
        Assert.Empty(await dbContext.Inventory.ToListAsync());
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConfirmAsync_InventoryCapacityExceeded_ThrowsConflictWithoutTransaction()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var order = CreateOrder(supplier, product, DateTimeOffset.UtcNow);
        dbContext.PurchaseOrders.Add(order);
        dbContext.Inventory.Add(new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 999_999_999_999_999m,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() => service.ConfirmAsync(order.Id));

        Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CancelAsync_DraftOrder_CancelsWithoutChangingInventoryOrTransactions()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var order = CreateOrder(supplier, product, DateTimeOffset.UtcNow);
        dbContext.PurchaseOrders.Add(order);
        dbContext.Inventory.Add(new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 5,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();
        var updatedAtUtcBeforeCancellation = order.UpdatedAtUtc;
        var service = CreateService(dbContext);

        var result = await service.CancelAsync(order.Id);

        Assert.Equal(PurchaseOrderStatus.Cancelled, result.Status);
        Assert.NotNull(result.CancelledAtUtc);
        Assert.Null(result.ConfirmedAtUtc);
        Assert.True(result.UpdatedAtUtc >= updatedAtUtcBeforeCancellation);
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

        Assert.StartsWith("Purchase order", exception.Message);
    }

    [Theory]
    [InlineData(PurchaseOrderStatus.Confirmed)]
    [InlineData(PurchaseOrderStatus.Cancelled)]
    public async Task CancelAsync_NonDraftOrder_ThrowsConflictWithoutChangingInventory(
        PurchaseOrderStatus status)
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var order = CreateOrder(supplier, product, DateTimeOffset.UtcNow);
        order.Status = status;
        dbContext.PurchaseOrders.Add(order);
        dbContext.Inventory.Add(new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 5,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ConflictException>(() => service.CancelAsync(order.Id));

        Assert.Equal(status, order.Status);
        Assert.Null(order.CancelledAtUtc);
        Assert.Equal(5, (await dbContext.Inventory.SingleAsync()).Quantity);
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_FractionalLineTotal_RoundsToTwoDecimalPlacesAwayFromZero()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var service = CreateService(dbContext);
        var request = new CreatePurchaseOrderRequest(
            supplier.Id,
            [new CreatePurchaseOrderItemRequest(product.Id, 1.005m, 1m)]);

        var result = await service.CreateAsync(request);

        Assert.Equal(1.01m, result.Items.Single().LineTotal);
        Assert.Equal(1.01m, result.TotalAmount);
    }

    [Fact]
    public async Task GetAllAsync_StatusAndInclusiveDateRangeFiltersBeforePagination()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        var fromDate = DateTimeOffset.UtcNow.AddDays(-2);
        var toDate = DateTimeOffset.UtcNow.AddDays(-1);
        var expected = CreateOrder(supplier, product, toDate);
        expected.Status = PurchaseOrderStatus.Confirmed;
        var outsideRange = CreateOrder(supplier, product, toDate.AddTicks(1));
        outsideRange.Status = PurchaseOrderStatus.Confirmed;
        var wrongStatus = CreateOrder(supplier, product, fromDate);
        dbContext.PurchaseOrders.AddRange(expected, outsideRange, wrongStatus);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.GetAllAsync(new PurchaseOrderListQuery(
            Status: PurchaseOrderStatus.Confirmed,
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
        var supplier = await SeedSupplierAsync(dbContext);
        var product = await SeedProductAsync(dbContext, "LAPTOP-001", "Laptop");
        dbContext.PurchaseOrders.Add(CreateOrder(supplier, product, DateTimeOffset.UtcNow));
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.GetAllAsync(new PurchaseOrderListQuery(Page: 2, Limit: 1));

        Assert.Empty(result.Items);
        Assert.Equal(1, result.TotalItems);
        Assert.Equal(1, result.TotalPages);
        Assert.True(result.HasPreviousPage);
        Assert.False(result.HasNextPage);
    }

    private static CreatePurchaseOrderRequest CreateRequest(Guid supplierId, Guid productId) =>
        new(
            supplierId,
            [new CreatePurchaseOrderItemRequest(productId, 2, 1000)]);

    private static PurchaseOrderService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<PurchaseOrderService>.Instance);

    private static async Task<Supplier> SeedSupplierAsync(
        AppDbContext dbContext,
        bool isActive = true)
    {
        var now = DateTimeOffset.UtcNow;
        var supplier = new Supplier
        {
            Id = Guid.NewGuid(),
            Name = "VietPro Supplier",
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Suppliers.Add(supplier);
        await dbContext.SaveChangesAsync();
        return supplier;
    }

    private static PurchaseOrder CreateOrder(
        Supplier supplier,
        Product product,
        DateTimeOffset orderedAtUtc,
        Guid? id = null)
    {
        var order = new PurchaseOrder
        {
            Id = id ?? Guid.NewGuid(),
            OrderNumber = $"PO-{Guid.NewGuid():N}",
            SupplierId = supplier.Id,
            Status = PurchaseOrderStatus.Draft,
            TotalAmount = 20,
            OrderedAtUtc = orderedAtUtc,
            CreatedAtUtc = orderedAtUtc,
            UpdatedAtUtc = orderedAtUtc
        };
        order.Items.Add(new PurchaseOrderItem
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 2,
            UnitPrice = 10,
            LineTotal = 20
        });

        return order;
    }

    private static async Task<Product> SeedProductAsync(
        AppDbContext dbContext,
        string sku,
        string name,
        bool isActive = true)
    {
        var now = DateTimeOffset.UtcNow;
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = name,
            Sku = sku,
            CostPrice = 100,
            SellingPrice = 120,
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            CategoryId = Guid.NewGuid(),
            UnitId = Guid.NewGuid()
        };

        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync();
        return product;
    }
}
