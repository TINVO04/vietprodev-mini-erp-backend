namespace VietProDev.MiniERP.Api.Features.Auth.Dtos;

public sealed record AuthTokenResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAtUtc);
