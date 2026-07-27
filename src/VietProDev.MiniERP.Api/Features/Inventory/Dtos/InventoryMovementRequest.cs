namespace VietProDev.MiniERP.Api.Features.Inventory.Dtos;

public sealed record InventoryMovementRequest(
    Guid ProductId,
    decimal Quantity,
    string Reason);
