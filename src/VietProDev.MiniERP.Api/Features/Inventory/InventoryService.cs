using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Inventory.Dtos;

namespace VietProDev.MiniERP.Api.Features.Inventory;

public sealed class InventoryService(
    AppDbContext dbContext,
    ILogger<InventoryService> logger) : IInventoryService
{
    private const string ManualReferenceType = "MANUAL";

    public async Task<InventoryResponse> ImportAsync(
        InventoryMovementRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);

        try
        {
            var product = await GetActiveProductForMovementAsync(
                request.ProductId,
                cancellationToken);
            var now = DateTimeOffset.UtcNow;
            decimal currentQuantity;

            if (dbContext.Database.IsRelational())
            {
                var inventoryId = Guid.NewGuid();
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO inventory (id, product_id, quantity, updated_at_utc)
                    VALUES ({inventoryId}, {product.Id}, {request.Quantity}, {now})
                    ON CONFLICT (product_id)
                    DO UPDATE SET
                        quantity = inventory.quantity + EXCLUDED.quantity,
                        updated_at_utc = EXCLUDED.updated_at_utc;
                    """,
                    cancellationToken);

                currentQuantity = await dbContext.Inventory
                    .AsNoTracking()
                    .Where(inventory => inventory.ProductId == product.Id)
                    .Select(inventory => inventory.Quantity)
                    .SingleAsync(cancellationToken);
            }
            else
            {
                var inventory = await dbContext.Inventory
                    .SingleOrDefaultAsync(
                        inventory => inventory.ProductId == product.Id,
                        cancellationToken);

                if (inventory is null)
                {
                    inventory = new VietProDev.MiniERP.Api.Data.Entities.Inventory
                    {
                        Id = Guid.NewGuid(),
                        ProductId = product.Id,
                        Quantity = request.Quantity,
                        UpdatedAtUtc = now
                    };
                    dbContext.Inventory.Add(inventory);
                }
                else
                {
                    inventory.Quantity += request.Quantity;
                    inventory.UpdatedAtUtc = now;
                }

                currentQuantity = inventory.Quantity;
            }

            dbContext.StockTransactions.Add(new StockTransaction
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Type = StockTransactionType.Import,
                Quantity = request.Quantity,
                Reason = request.Reason.Trim(),
                ReferenceType = ManualReferenceType,
                CreatedAtUtc = now
            });

            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            logger.LogInformation(
                "Imported {Quantity} units into inventory for product {ProductId}. New quantity is {CurrentQuantity}.",
                request.Quantity,
                product.Id,
                currentQuantity);

            return new InventoryResponse(
                product.Id,
                product.Name,
                product.Sku,
                currentQuantity,
                now);
        }
        catch (Exception exception)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            logger.LogError(
                exception,
                "Inventory import failed for product {ProductId}; the transaction was rolled back.",
                request.ProductId);
            throw;
        }
    }

    public async Task<InventoryResponse> ExportAsync(
        InventoryMovementRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);

        try
        {
            var product = await GetActiveProductForMovementAsync(
                request.ProductId,
                cancellationToken);
            var now = DateTimeOffset.UtcNow;
            decimal currentQuantity;

            if (dbContext.Database.IsRelational())
            {
                var affectedRows = await dbContext.Inventory
                    .Where(inventory =>
                        inventory.ProductId == product.Id &&
                        inventory.Quantity >= request.Quantity)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                inventory => inventory.Quantity,
                                inventory => inventory.Quantity - request.Quantity)
                            .SetProperty(
                                inventory => inventory.UpdatedAtUtc,
                                now),
                        cancellationToken);

                if (affectedRows == 0)
                {
                    logger.LogWarning(
                        "Inventory export rejected for product {ProductId}: requested quantity {RequestedQuantity} exceeds available stock or inventory does not exist.",
                        product.Id,
                        request.Quantity);
                    throw CreateInsufficientInventoryException(product.Id);
                }

                currentQuantity = await dbContext.Inventory
                    .AsNoTracking()
                    .Where(inventory => inventory.ProductId == product.Id)
                    .Select(inventory => inventory.Quantity)
                    .SingleAsync(cancellationToken);
            }
            else
            {
                var inventory = await dbContext.Inventory
                    .SingleOrDefaultAsync(
                        inventory => inventory.ProductId == product.Id,
                        cancellationToken);

                if (inventory is null || inventory.Quantity < request.Quantity)
                {
                    logger.LogWarning(
                        "Inventory export rejected for product {ProductId}: requested quantity {RequestedQuantity} exceeds available stock or inventory does not exist.",
                        product.Id,
                        request.Quantity);
                    throw CreateInsufficientInventoryException(product.Id);
                }

                inventory.Quantity -= request.Quantity;
                inventory.UpdatedAtUtc = now;
                currentQuantity = inventory.Quantity;
            }

            dbContext.StockTransactions.Add(new StockTransaction
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Type = StockTransactionType.Export,
                Quantity = request.Quantity,
                Reason = request.Reason.Trim(),
                ReferenceType = ManualReferenceType,
                CreatedAtUtc = now
            });

            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            logger.LogInformation(
                "Exported {Quantity} units from inventory for product {ProductId}. New quantity is {CurrentQuantity}.",
                request.Quantity,
                product.Id,
                currentQuantity);

            return new InventoryResponse(
                product.Id,
                product.Name,
                product.Sku,
                currentQuantity,
                now);
        }
        catch (ConflictException)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            throw;
        }
        catch (Exception exception)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            logger.LogError(
                exception,
                "Inventory export failed for product {ProductId}; the transaction was rolled back.",
                request.ProductId);
            throw;
        }
    }

    public async Task<InventoryResponse> GetByProductIdAsync(
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        var inventory = await dbContext.Products
            .AsNoTracking()
            .Where(product => product.Id == productId && product.IsActive)
            .Select(product => new InventoryResponse(
                product.Id,
                product.Name,
                product.Sku,
                product.Inventory == null ? 0 : product.Inventory.Quantity,
                product.Inventory == null ? null : product.Inventory.UpdatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);

        return inventory
            ?? throw new NotFoundException($"Product '{productId}' was not found.");
    }

    public async Task<IReadOnlyList<StockTransactionResponse>> GetTransactionsAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.StockTransactions
            .AsNoTracking()
            .OrderByDescending(transaction => transaction.CreatedAtUtc)
            .ThenByDescending(transaction => transaction.Id)
            .Select(transaction => new StockTransactionResponse(
                transaction.Id,
                transaction.ProductId,
                transaction.Product.Name,
                transaction.Product.Sku,
                transaction.Type,
                transaction.Quantity,
                transaction.Reason,
                transaction.ReferenceType,
                transaction.ReferenceId,
                transaction.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    private async Task<Product> GetActiveProductForMovementAsync(
        Guid productId,
        CancellationToken cancellationToken)
    {
        await LockProductAsync(productId, cancellationToken);

        return await dbContext.Products
            .AsNoTracking()
            .SingleOrDefaultAsync(
                product => product.Id == productId && product.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Product '{productId}' was not found.");
    }

    private async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        CancellationToken cancellationToken)
    {
        return dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
    }

    private async Task LockProductAsync(
        Guid productId,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM products WHERE id = {productId} FOR UPDATE",
            cancellationToken);
    }

    private static ConflictException CreateInsufficientInventoryException(Guid productId) =>
        new($"Insufficient inventory for product '{productId}'.");
}
