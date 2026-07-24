namespace VietProDev.MiniERP.Api.Features.Units.Dtos;

public sealed record UnitResponse(
    Guid Id,
    string Name,
    string? Symbol,
    bool IsActive);
