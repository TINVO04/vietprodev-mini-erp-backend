namespace VietProDev.MiniERP.Api.Features.Auth.Dtos;

public sealed record RegisterRequest(
    string Email,
    string Password);
