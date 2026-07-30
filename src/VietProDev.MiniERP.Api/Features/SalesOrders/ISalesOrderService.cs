using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.SalesOrders;

public interface ISalesOrderService
{
    Task<SalesOrderResponse> CreateAsync(
        CreateSalesOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SalesOrderResponse>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<SalesOrderResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<SalesOrderResponse> ConfirmAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<SalesOrderResponse> CancelAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
