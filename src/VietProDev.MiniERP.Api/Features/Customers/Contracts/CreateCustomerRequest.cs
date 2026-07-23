namespace VietProDev.MiniERP.Api.Features.Customers.Contracts;

public sealed record CreateCustomerRequest(
    string Name,
    string? Email,
    string? Phone,
    string? Address);
