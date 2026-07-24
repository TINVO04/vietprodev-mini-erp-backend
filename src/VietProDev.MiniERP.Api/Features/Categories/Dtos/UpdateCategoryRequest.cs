namespace VietProDev.MiniERP.Api.Features.Categories.Dtos;

public sealed record UpdateCategoryRequest(
    string Name,
    string? Description);
