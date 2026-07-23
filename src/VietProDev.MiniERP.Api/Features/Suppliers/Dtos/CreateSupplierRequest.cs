namespace VietProDev.MiniERP.Api.Features.Suppliers.Dtos;

public sealed record CreateSupplierRequest(
    string Name,
    string? Email,
    string? Phone,
    string? Address);
