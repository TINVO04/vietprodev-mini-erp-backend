namespace VietProDev.MiniERP.Api.Features.Auth.Dtos;

public sealed record UserProfileResponse(
    Guid Id,
    string Email,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAtUtc);
