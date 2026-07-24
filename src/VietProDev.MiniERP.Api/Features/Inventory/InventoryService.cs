using Microsoft.EntityFrameworkCore;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Features.Inventory.Dtos;

namespace VietProDev.MiniERP.Api.Features.Inventory;

public sealed class InventoryService(AppDbContext dbContext) : IInventoryService
{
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
}
