namespace VietProDev.MiniERP.Api.Features.Customers.Dtos;

public sealed record UpdateCustomerRequest(
    string Name,
    string? Email,
    string? Phone,
    string? Address);
