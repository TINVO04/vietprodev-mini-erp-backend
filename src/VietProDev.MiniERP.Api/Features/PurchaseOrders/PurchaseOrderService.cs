using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.PurchaseOrders;

public sealed class PurchaseOrderService(
    AppDbContext dbContext,
    ILogger<PurchaseOrderService> logger) : IPurchaseOrderService
{
    private const decimal MaximumMoney = 9_999_999_999_999_999.99m;
    private const decimal MaximumInventoryQuantity = 999_999_999_999_999.999m;
    private const string PurchaseOrderReferenceType = "PURCHASE_ORDER";

    public async Task<PurchaseOrderResponse> CreateAsync(
        CreatePurchaseOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var requestedItems = request.Items
            ?? throw CreateValidationException(
                nameof(CreatePurchaseOrderRequest.Items),
                "Purchase order items are required.");
        var productIds = requestedItems
            .Select(item => item.ProductId)
            .Distinct()
            .Order()
            .ToArray();

        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);

        try
        {
            var supplier = await GetActiveSupplierAsync(request.SupplierId, cancellationToken);
            var products = await GetActiveProductsAsync(productIds, cancellationToken);
            EnsureAllProductsWereFound(productIds, products);

            var productsById = products.ToDictionary(product => product.Id);
            var now = DateTimeOffset.UtcNow;
            var order = new PurchaseOrder
            {
                Id = Guid.NewGuid(),
                OrderNumber = CreateOrderNumber(now),
                SupplierId = supplier.Id,
                Status = PurchaseOrderStatus.Draft,
                OrderedAtUtc = now,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            decimal totalAmount = 0;
            foreach (var requestedItem in requestedItems)
            {
                var lineTotal = CalculateLineTotal(requestedItem);
                totalAmount = AddToTotal(totalAmount, lineTotal);

                order.Items.Add(new PurchaseOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = requestedItem.ProductId,
                    Quantity = requestedItem.Quantity,
                    UnitPrice = requestedItem.UnitPrice,
                    LineTotal = lineTotal
                });
            }

            order.TotalAmount = totalAmount;
            dbContext.PurchaseOrders.Add(order);
            await SaveChangesHandlingOrderNumberConflictAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            logger.LogInformation(
                "Purchase order {PurchaseOrderId} with number {OrderNumber} was created.",
                order.Id,
                order.OrderNumber);

            return MapToResponse(order, supplier, productsById);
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

    public async Task<PaginatedResponse<PurchaseOrderResponse>> GetAllAsync(
        PurchaseOrderListQuery query,
        CancellationToken cancellationToken = default)
    {
        var purchaseOrders = dbContext.PurchaseOrders.AsNoTracking();

        if (query.Status.HasValue)
        {
            purchaseOrders = purchaseOrders.Where(order => order.Status == query.Status.Value);
        }

        if (query.FromDate.HasValue)
        {
            purchaseOrders = purchaseOrders.Where(order => order.OrderedAtUtc >= query.FromDate.Value);
        }

        if (query.ToDate.HasValue)
        {
            purchaseOrders = purchaseOrders.Where(order => order.OrderedAtUtc <= query.ToDate.Value);
        }

        var totalItems = await purchaseOrders.CountAsync(cancellationToken);
        var items = await purchaseOrders
            .OrderByDescending(order => order.OrderedAtUtc)
            .ThenByDescending(order => order.Id)
            .Skip((query.Page - 1) * query.Limit)
            .Take(query.Limit)
            .Select(order => new PurchaseOrderResponse(
                order.Id,
                order.OrderNumber,
                order.SupplierId,
                order.Supplier.Name,
                order.Status,
                order.TotalAmount,
                order.OrderedAtUtc,
                order.ConfirmedAtUtc,
                order.CancelledAtUtc,
                order.CreatedAtUtc,
                order.UpdatedAtUtc,
                order.Items
                    .OrderBy(item => item.Product.Name)
                    .ThenBy(item => item.ProductId)
                    .Select(item => new PurchaseOrderItemResponse(
                        item.Id,
                        item.ProductId,
                        item.Product.Name,
                        item.Product.Sku,
                        item.Quantity,
                        item.UnitPrice,
                        item.LineTotal))
                    .ToList()))
            .ToListAsync(cancellationToken);

        return PaginatedResponse<PurchaseOrderResponse>.Create(
            items,
            query.Page,
            query.Limit,
            totalItems);
    }

    public async Task<PurchaseOrderResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var order = await dbContext.PurchaseOrders
            .AsNoTracking()
            .Where(order => order.Id == id)
            .Select(order => new PurchaseOrderResponse(
                order.Id,
                order.OrderNumber,
                order.SupplierId,
                order.Supplier.Name,
                order.Status,
                order.TotalAmount,
                order.OrderedAtUtc,
                order.ConfirmedAtUtc,
                order.CancelledAtUtc,
                order.CreatedAtUtc,
                order.UpdatedAtUtc,
                order.Items
                    .OrderBy(item => item.Product.Name)
                    .ThenBy(item => item.ProductId)
                    .Select(item => new PurchaseOrderItemResponse(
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
            ?? throw new NotFoundException($"Purchase order '{id}' was not found.");
    }

    public async Task<PurchaseOrderResponse> ConfirmAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);

        try
        {
            await LockPurchaseOrderAsync(id, cancellationToken);
            var order = await dbContext.PurchaseOrders
                .Include(purchaseOrder => purchaseOrder.Supplier)
                .Include(purchaseOrder => purchaseOrder.Items)
                .SingleOrDefaultAsync(purchaseOrder => purchaseOrder.Id == id, cancellationToken)
                ?? throw new NotFoundException($"Purchase order '{id}' was not found.");

            EnsureOrderCanBeConfirmed(order);

            var productIds = order.Items
                .Select(item => item.ProductId)
                .Distinct()
                .Order()
                .ToArray();
            await LockProductsAsync(productIds, cancellationToken);
            var products = await dbContext.Products
                .AsNoTracking()
                .Where(product => productIds.Contains(product.Id) && product.IsActive)
                .OrderBy(product => product.Id)
                .ToListAsync(cancellationToken);
            EnsureAllProductsWereFound(productIds, products);

            var now = DateTimeOffset.UtcNow;
            foreach (var item in order.Items.OrderBy(item => item.ProductId))
            {
                await ImportInventoryAsync(item.ProductId, item.Quantity, now, cancellationToken);
                dbContext.StockTransactions.Add(new StockTransaction
                {
                    Id = Guid.NewGuid(),
                    ProductId = item.ProductId,
                    Type = StockTransactionType.Import,
                    Quantity = item.Quantity,
                    Reason = $"Purchase order {order.OrderNumber} confirmed.",
                    ReferenceType = PurchaseOrderReferenceType,
                    ReferenceId = order.Id,
                    CreatedAtUtc = now
                });
            }

            order.Status = PurchaseOrderStatus.Confirmed;
            order.ConfirmedAtUtc = now;
            order.UpdatedAtUtc = now;
            await dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            logger.LogInformation(
                "Purchase order {PurchaseOrderId} with number {OrderNumber} was confirmed.",
                order.Id,
                order.OrderNumber);

            return MapToResponse(
                order,
                order.Supplier,
                products.ToDictionary(product => product.Id));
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

    public async Task<PurchaseOrderResponse> CancelAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);

        try
        {
            await LockPurchaseOrderAsync(id, cancellationToken);
            var order = await dbContext.PurchaseOrders
                .Include(purchaseOrder => purchaseOrder.Supplier)
                .Include(purchaseOrder => purchaseOrder.Items)
                    .ThenInclude(item => item.Product)
                .SingleOrDefaultAsync(purchaseOrder => purchaseOrder.Id == id, cancellationToken)
                ?? throw new NotFoundException($"Purchase order '{id}' was not found.");

            EnsureOrderCanBeCancelled(order);

            var now = DateTimeOffset.UtcNow;
            order.Status = PurchaseOrderStatus.Cancelled;
            order.CancelledAtUtc = now;
            order.UpdatedAtUtc = now;
            await dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            logger.LogInformation(
                "Purchase order {PurchaseOrderId} with number {OrderNumber} was cancelled.",
                order.Id,
                order.OrderNumber);

            return MapToResponse(
                order,
                order.Supplier,
                order.Items.ToDictionary(item => item.ProductId, item => item.Product));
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

    private async Task<Supplier> GetActiveSupplierAsync(
        Guid supplierId,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.IsRelational())
        {
            return await dbContext.Suppliers
                .FromSqlInterpolated(
                    $"SELECT * FROM suppliers WHERE id = {supplierId} AND is_active = TRUE FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException($"Supplier '{supplierId}' was not found.");
        }

        return await dbContext.Suppliers
            .SingleOrDefaultAsync(
                supplier => supplier.Id == supplierId && supplier.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Supplier '{supplierId}' was not found.");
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

    private static decimal CalculateLineTotal(CreatePurchaseOrderItemRequest item)
    {
        try
        {
            var lineTotal = decimal.Round(
                checked(item.Quantity * item.UnitPrice),
                2,
                MidpointRounding.AwayFromZero);

            if (lineTotal > MaximumMoney)
            {
                throw CreateValidationException(
                    nameof(CreatePurchaseOrderRequest.Items),
                    $"Line total for product '{item.ProductId}' exceeds the supported amount.");
            }

            return lineTotal;
        }
        catch (OverflowException)
        {
            throw CreateValidationException(
                nameof(CreatePurchaseOrderRequest.Items),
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
                    nameof(CreatePurchaseOrderRequest.Items),
                    "Purchase order total amount exceeds the supported amount.");
            }

            return total;
        }
        catch (OverflowException)
        {
            throw CreateValidationException(
                nameof(CreatePurchaseOrderRequest.Items),
                "Purchase order total amount exceeds the supported amount.");
        }
    }

    private static void EnsureOrderCanBeConfirmed(PurchaseOrder order)
    {
        if (order.Status != PurchaseOrderStatus.Draft)
        {
            throw new ConflictException(
                $"Purchase order '{order.Id}' cannot be confirmed from status '{order.Status}'.");
        }
    }

    private static void EnsureOrderCanBeCancelled(PurchaseOrder order)
    {
        if (order.Status != PurchaseOrderStatus.Draft)
        {
            throw new ConflictException(
                $"Purchase order '{order.Id}' cannot be cancelled from status '{order.Status}'.");
        }
    }

    private async Task ImportInventoryAsync(
        Guid productId,
        decimal quantity,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.IsRelational())
        {
            var inventoryId = Guid.NewGuid();
            var affectedRows = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO inventory (id, product_id, quantity, updated_at_utc)
                VALUES ({inventoryId}, {productId}, {quantity}, {now})
                ON CONFLICT (product_id)
                DO UPDATE SET
                    quantity = inventory.quantity + EXCLUDED.quantity,
                    updated_at_utc = EXCLUDED.updated_at_utc
                WHERE inventory.quantity <= {MaximumInventoryQuantity} - EXCLUDED.quantity;
                """,
                cancellationToken);

            if (affectedRows == 0)
            {
                throw CreateInventoryCapacityException(productId);
            }

            return;
        }

        var inventory = await dbContext.Inventory
            .SingleOrDefaultAsync(item => item.ProductId == productId, cancellationToken);
        if (inventory is null)
        {
            dbContext.Inventory.Add(new Data.Entities.Inventory
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                Quantity = quantity,
                UpdatedAtUtc = now
            });
            return;
        }

        if (inventory.Quantity > MaximumInventoryQuantity - quantity)
        {
            throw CreateInventoryCapacityException(productId);
        }

        inventory.Quantity = checked(inventory.Quantity + quantity);
        inventory.UpdatedAtUtc = now;
    }

    private async Task LockPurchaseOrderAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM purchase_orders WHERE id = {id} FOR UPDATE",
            cancellationToken);
    }

    private async Task LockProductsAsync(
        IReadOnlyList<Guid> productIds,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        var orderedProductIds = productIds
            .Distinct()
            .Order()
            .ToArray();

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM products WHERE id = ANY({orderedProductIds}) ORDER BY id FOR UPDATE",
            cancellationToken);
    }

    private async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        CancellationToken cancellationToken) =>
        dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

    private static ConflictException CreateInventoryCapacityException(Guid productId) =>
        new($"Inventory capacity would be exceeded for product '{productId}'.");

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
                ConstraintName: "ux_purchase_orders_order_number"
            })
        {
            logger.LogWarning(
                "The purchase order number unique constraint {ConstraintName} was violated.",
                "ux_purchase_orders_order_number");

            throw new ConflictException("Purchase order number already exists.");
        }
    }

    private static string CreateOrderNumber(DateTimeOffset now) =>
        $"PO-{now:yyyyMMdd}-{Guid.NewGuid():N}";

    private static ValidationException CreateValidationException(
        string propertyName,
        string message) =>
        new([new ValidationFailure(propertyName, message)]);

    private static PurchaseOrderResponse MapToResponse(
        PurchaseOrder order,
        Supplier supplier,
        IReadOnlyDictionary<Guid, Product> productsById) =>
        new(
            order.Id,
            order.OrderNumber,
            supplier.Id,
            supplier.Name,
            order.Status,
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
                    return new PurchaseOrderItemResponse(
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
