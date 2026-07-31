namespace VietProDev.MiniERP.Api.Features.Users.Dtos;

public sealed record UserRoleResponse(
    Guid UserId,
    string Email,
    Guid RoleId,
    string RoleName,
    DateTimeOffset AssignedAtUtc);
