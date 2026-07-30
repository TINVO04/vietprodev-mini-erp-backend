namespace VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

public sealed record CreateSalesOrderRequest(
    Guid CustomerId,
    IReadOnlyList<CreateSalesOrderItemRequest>? Items);
