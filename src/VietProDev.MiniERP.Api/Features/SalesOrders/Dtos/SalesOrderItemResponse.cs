namespace VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

public sealed record SalesOrderItemResponse(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string ProductSku,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);
