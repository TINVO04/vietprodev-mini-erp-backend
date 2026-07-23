namespace VietProDev.MiniERP.Api.Features.Customers.Dtos;

public sealed record CreateCustomerRequest(
    string Name,
    string? Email,
    string? Phone,
    string? Address);
