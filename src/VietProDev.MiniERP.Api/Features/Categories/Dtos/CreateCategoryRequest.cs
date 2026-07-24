namespace VietProDev.MiniERP.Api.Features.Categories.Dtos;

public sealed record CreateCategoryRequest(
    string Name,
    string? Description);
