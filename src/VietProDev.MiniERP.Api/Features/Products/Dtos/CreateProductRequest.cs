namespace VietProDev.MiniERP.Api.Features.Products.Dtos;

public sealed record CreateProductRequest(
    string Name,
    string Sku,
    string? Description,
    decimal CostPrice,
    decimal SellingPrice,
    Guid CategoryId,
    Guid UnitId);
