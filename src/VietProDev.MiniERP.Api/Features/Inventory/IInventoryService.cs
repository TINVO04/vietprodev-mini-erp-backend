using VietProDev.MiniERP.Api.Features.Inventory.Dtos;

namespace VietProDev.MiniERP.Api.Features.Inventory;

public interface IInventoryService
{
    Task<InventoryResponse> ImportAsync(
        InventoryMovementRequest request,
        CancellationToken cancellationToken = default);

    Task<InventoryResponse> ExportAsync(
        InventoryMovementRequest request,
        CancellationToken cancellationToken = default);

    Task<InventoryResponse> GetByProductIdAsync(
        Guid productId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StockTransactionResponse>> GetTransactionsAsync(
        CancellationToken cancellationToken = default);
}
