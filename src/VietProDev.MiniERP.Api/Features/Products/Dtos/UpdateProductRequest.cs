namespace VietProDev.MiniERP.Api.Features.Products.Dtos;

public sealed record UpdateProductRequest(
    string Name,
    string Sku,
    string? Description,
    decimal CostPrice,
    decimal SellingPrice,
    Guid CategoryId,
    Guid UnitId);
