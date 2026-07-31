using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.PurchaseOrders;

public interface IPurchaseOrderService
{
    Task<PurchaseOrderResponse> CreateAsync(
        CreatePurchaseOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<PaginatedResponse<PurchaseOrderResponse>> GetAllAsync(
        PurchaseOrderListQuery query,
        CancellationToken cancellationToken = default);

    Task<PurchaseOrderResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<PurchaseOrderResponse> ConfirmAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<PurchaseOrderResponse> CancelAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
