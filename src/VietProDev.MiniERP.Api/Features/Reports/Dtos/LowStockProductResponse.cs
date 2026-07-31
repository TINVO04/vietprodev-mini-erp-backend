namespace VietProDev.MiniERP.Api.Features.Reports.Dtos;

public sealed record LowStockProductResponse(
    Guid ProductId,
    string Sku,
    string ProductName,
    Guid UnitId,
    string UnitName,
    string? UnitSymbol,
    decimal CurrentQuantity,
    decimal Threshold);
