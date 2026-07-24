using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Features.Inventory.Dtos;

public sealed record StockTransactionResponse(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string ProductSku,
    StockTransactionType Type,
    decimal Quantity,
    string Reason,
    string? ReferenceType,
    Guid? ReferenceId,
    DateTimeOffset CreatedAtUtc);
