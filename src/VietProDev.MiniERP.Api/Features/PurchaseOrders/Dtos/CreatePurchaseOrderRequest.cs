namespace VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

public sealed record CreatePurchaseOrderRequest(
    Guid SupplierId,
    IReadOnlyList<CreatePurchaseOrderItemRequest>? Items);
