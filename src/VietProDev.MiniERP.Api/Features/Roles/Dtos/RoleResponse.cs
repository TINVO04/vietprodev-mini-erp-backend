namespace VietProDev.MiniERP.Api.Features.Roles.Dtos;

public sealed record RoleResponse(
    Guid Id,
    string Name,
    string? Description);
