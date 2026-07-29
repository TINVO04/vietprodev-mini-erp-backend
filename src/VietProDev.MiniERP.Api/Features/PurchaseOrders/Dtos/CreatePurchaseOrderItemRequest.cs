namespace VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

public sealed record CreatePurchaseOrderItemRequest(
    Guid ProductId,
    decimal Quantity,
    decimal UnitPrice);
