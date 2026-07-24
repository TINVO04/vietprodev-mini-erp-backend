namespace VietProDev.MiniERP.Api.Features.Categories.Dtos;

public sealed record CategoryResponse(
    Guid Id,
    string Name,
    string? Description,
    bool IsActive);
