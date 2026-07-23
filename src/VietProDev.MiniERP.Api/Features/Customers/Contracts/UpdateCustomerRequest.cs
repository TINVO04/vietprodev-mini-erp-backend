namespace VietProDev.MiniERP.Api.Features.Customers.Contracts;

public sealed record UpdateCustomerRequest(
    string Name,
    string? Email,
    string? Phone,
    string? Address,
    bool IsActive);
