namespace VietProDev.MiniERP.Api.Features.Products.Dtos;

public sealed record ProductResponse(
    Guid Id,
    string Name,
    string Sku,
    string? Description,
    decimal CostPrice,
    decimal SellingPrice,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    Guid CategoryId,
    string CategoryName,
    Guid UnitId,
    string UnitName,
    string? UnitSymbol);
