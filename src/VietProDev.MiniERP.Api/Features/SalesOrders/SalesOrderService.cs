using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.SalesOrders;

public sealed class SalesOrderService(
    AppDbContext dbContext,
    ILogger<SalesOrderService> logger)
{
    private const decimal MaximumMoney = 9_999_999_999_999_999.99m;

    public async Task<SalesOrderResponse> CreateAsync(
        CreateSalesOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var requestedItems = request.Items
            ?? throw CreateValidationException(
                nameof(CreateSalesOrderRequest.Items),
                "Sales order items are required.");
        var productIds = requestedItems
            .Select(item => item.ProductId)
            .Distinct()
            .Order()
            .ToArray();

        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);

        try
        {
            var customer = await GetActiveCustomerAsync(request.CustomerId, cancellationToken);
            var products = await GetActiveProductsAsync(productIds, cancellationToken);
            EnsureAllProductsWereFound(productIds, products);

            var inventoryByProductId = await GetInventoryByProductIdAsync(
                productIds,
                cancellationToken);
            EnsureSufficientInventory(requestedItems, inventoryByProductId);

            var productsById = products.ToDictionary(product => product.Id);
            var now = DateTimeOffset.UtcNow;
            var order = new SalesOrder
            {
                Id = Guid.NewGuid(),
                OrderNumber = CreateOrderNumber(now),
                CustomerId = customer.Id,
                Status = SalesOrderStatus.Draft,
                PaymentStatus = PaymentStatus.Unpaid,
                OrderedAtUtc = now,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            decimal totalAmount = 0;
            foreach (var requestedItem in requestedItems)
            {
                var product = productsById[requestedItem.ProductId];
                var lineTotal = CalculateLineTotal(requestedItem, product.SellingPrice);
                totalAmount = AddToTotal(totalAmount, lineTotal);

                order.Items.Add(new SalesOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = product.Id,
                    Quantity = requestedItem.Quantity,
                    UnitPrice = product.SellingPrice,
                    LineTotal = lineTotal
                });
            }

            order.TotalAmount = totalAmount;
            dbContext.SalesOrders.Add(order);
            await SaveChangesHandlingOrderNumberConflictAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            logger.LogInformation(
                "Sales order {SalesOrderId} with number {OrderNumber} was created.",
                order.Id,
                order.OrderNumber);

            return MapToResponse(order, customer, productsById);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            throw;
        }
    }

    public async Task<IReadOnlyList<SalesOrderResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.SalesOrders
            .AsNoTracking()
            .OrderByDescending(order => order.OrderedAtUtc)
            .ThenByDescending(order => order.Id)
            .Select(order => new SalesOrderResponse(
                order.Id,
                order.OrderNumber,
                order.CustomerId,
                order.Customer.Name,
                order.Status,
                order.PaymentStatus,
                order.TotalAmount,
                order.OrderedAtUtc,
                order.ConfirmedAtUtc,
                order.CancelledAtUtc,
                order.CreatedAtUtc,
                order.UpdatedAtUtc,
                order.Items
                    .OrderBy(item => item.Product.Name)
                    .ThenBy(item => item.ProductId)
                    .Select(item => new SalesOrderItemResponse(
                        item.Id,
                        item.ProductId,
                        item.Product.Name,
                        item.Product.Sku,
                        item.Quantity,
                        item.UnitPrice,
                        item.LineTotal))
                    .ToList()))
            .ToListAsync(cancellationToken);
    }

    public async Task<SalesOrderResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var order = await dbContext.SalesOrders
            .AsNoTracking()
            .Where(order => order.Id == id)
            .Select(order => new SalesOrderResponse(
                order.Id,
                order.OrderNumber,
                order.CustomerId,
                order.Customer.Name,
                order.Status,
                order.PaymentStatus,
                order.TotalAmount,
                order.OrderedAtUtc,
                order.ConfirmedAtUtc,
                order.CancelledAtUtc,
                order.CreatedAtUtc,
                order.UpdatedAtUtc,
                order.Items
                    .OrderBy(item => item.Product.Name)
                    .ThenBy(item => item.ProductId)
                    .Select(item => new SalesOrderItemResponse(
                        item.Id,
                        item.ProductId,
                        item.Product.Name,
                        item.Product.Sku,
                        item.Quantity,
                        item.UnitPrice,
                        item.LineTotal))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

        return order
            ?? throw new NotFoundException($"Sales order '{id}' was not found.");
    }

    private async Task<Customer> GetActiveCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.IsRelational())
        {
            return await dbContext.Customers
                .FromSqlInterpolated(
                    $"SELECT * FROM customers WHERE id = {customerId} AND is_active = TRUE FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException($"Customer '{customerId}' was not found.");
        }

        return await dbContext.Customers
            .SingleOrDefaultAsync(
                customer => customer.Id == customerId && customer.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Customer '{customerId}' was not found.");
    }

    private async Task<IReadOnlyList<Product>> GetActiveProductsAsync(
        Guid[] productIds,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.IsRelational())
        {
            return await dbContext.Products
                .FromSqlInterpolated(
                    $"SELECT * FROM products WHERE id = ANY({productIds}) AND is_active = TRUE ORDER BY id FOR UPDATE")
                .ToListAsync(cancellationToken);
        }

        return await dbContext.Products
            .Where(product => productIds.Contains(product.Id) && product.IsActive)
            .OrderBy(product => product.Id)
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyDictionary<Guid, decimal>> GetInventoryByProductIdAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken) =>
        await dbContext.Inventory
            .AsNoTracking()
            .Where(inventory => productIds.Contains(inventory.ProductId))
            .ToDictionaryAsync(
                inventory => inventory.ProductId,
                inventory => inventory.Quantity,
                cancellationToken);

    private static void EnsureAllProductsWereFound(
        IReadOnlyCollection<Guid> requestedProductIds,
        IReadOnlyCollection<Product> products)
    {
        var foundProductIds = products.Select(product => product.Id).ToHashSet();
        var missingProductIds = requestedProductIds
            .Where(productId => !foundProductIds.Contains(productId))
            .ToArray();

        if (missingProductIds.Length > 0)
        {
            throw new NotFoundException(
                $"Products '{string.Join(", ", missingProductIds)}' were not found.");
        }
    }

    private static void EnsureSufficientInventory(
        IReadOnlyList<CreateSalesOrderItemRequest> requestedItems,
        IReadOnlyDictionary<Guid, decimal> inventoryByProductId)
    {
        foreach (var item in requestedItems)
        {
            if (!inventoryByProductId.TryGetValue(item.ProductId, out var availableQuantity)
                || availableQuantity < item.Quantity)
            {
                throw new ConflictException(
                    $"Insufficient inventory for product '{item.ProductId}'.");
            }
        }
    }

    private static decimal CalculateLineTotal(
        CreateSalesOrderItemRequest item,
        decimal unitPrice)
    {
        try
        {
            var lineTotal = decimal.Round(
                checked(item.Quantity * unitPrice),
                2,
                MidpointRounding.AwayFromZero);

            if (lineTotal > MaximumMoney)
            {
                throw CreateValidationException(
                    nameof(CreateSalesOrderRequest.Items),
                    $"Line total for product '{item.ProductId}' exceeds the supported amount.");
            }

            return lineTotal;
        }
        catch (OverflowException)
        {
            throw CreateValidationException(
                nameof(CreateSalesOrderRequest.Items),
                $"Line total for product '{item.ProductId}' exceeds the supported amount.");
        }
    }

    private static decimal AddToTotal(decimal currentTotal, decimal lineTotal)
    {
        try
        {
            var total = checked(currentTotal + lineTotal);
            if (total > MaximumMoney)
            {
                throw CreateValidationException(
                    nameof(CreateSalesOrderRequest.Items),
                    "Sales order total amount exceeds the supported amount.");
            }

            return total;
        }
        catch (OverflowException)
        {
            throw CreateValidationException(
                nameof(CreateSalesOrderRequest.Items),
                "Sales order total amount exceeds the supported amount.");
        }
    }

    private async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        CancellationToken cancellationToken) =>
        dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

    private async Task SaveChangesHandlingOrderNumberConflictAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "ux_sales_orders_order_number"
            })
        {
            logger.LogWarning(
                "The sales order number unique constraint {ConstraintName} was violated.",
                "ux_sales_orders_order_number");

            throw new ConflictException("Sales order number already exists.");
        }
    }

    private static string CreateOrderNumber(DateTimeOffset now) =>
        $"SO-{now:yyyyMMdd}-{Guid.NewGuid():N}";

    private static ValidationException CreateValidationException(
        string propertyName,
        string message) =>
        new([new ValidationFailure(propertyName, message)]);

    private static SalesOrderResponse MapToResponse(
        SalesOrder order,
        Customer customer,
        IReadOnlyDictionary<Guid, Product> productsById) =>
        new(
            order.Id,
            order.OrderNumber,
            customer.Id,
            customer.Name,
            order.Status,
            order.PaymentStatus,
            order.TotalAmount,
            order.OrderedAtUtc,
            order.ConfirmedAtUtc,
            order.CancelledAtUtc,
            order.CreatedAtUtc,
            order.UpdatedAtUtc,
            order.Items
                .Select(item =>
                {
                    var product = productsById[item.ProductId];
                    return new SalesOrderItemResponse(
                        item.Id,
                        product.Id,
                        product.Name,
                        product.Sku,
                        item.Quantity,
                        item.UnitPrice,
                        item.LineTotal);
                })
                .ToList());
}
