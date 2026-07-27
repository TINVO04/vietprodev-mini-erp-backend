namespace VietProDev.MiniERP.Api.Features.Suppliers.Dtos;

public sealed record SupplierResponse(
    Guid Id,
    string Name,
    string? Email,
    string? Phone,
    string? Address,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);
