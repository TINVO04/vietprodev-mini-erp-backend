namespace VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

public sealed record PurchaseOrderItemResponse(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string ProductSku,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);
