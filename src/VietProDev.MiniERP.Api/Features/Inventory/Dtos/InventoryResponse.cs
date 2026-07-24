namespace VietProDev.MiniERP.Api.Features.Inventory.Dtos;

public sealed record InventoryResponse(
    Guid ProductId,
    string ProductName,
    string ProductSku,
    decimal Quantity,
    DateTimeOffset? UpdatedAtUtc);
