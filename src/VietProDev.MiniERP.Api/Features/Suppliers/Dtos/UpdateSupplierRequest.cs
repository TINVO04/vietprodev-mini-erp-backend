namespace VietProDev.MiniERP.Api.Features.Suppliers.Dtos;

public sealed record UpdateSupplierRequest(
    string Name,
    string? Email,
    string? Phone,
    string? Address);
