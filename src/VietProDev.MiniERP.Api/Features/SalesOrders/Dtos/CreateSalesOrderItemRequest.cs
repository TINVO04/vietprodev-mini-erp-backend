namespace VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

public sealed record CreateSalesOrderItemRequest(
    Guid ProductId,
    decimal Quantity);
