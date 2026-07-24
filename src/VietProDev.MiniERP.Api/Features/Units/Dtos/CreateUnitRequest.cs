namespace VietProDev.MiniERP.Api.Features.Units.Dtos;

public sealed record CreateUnitRequest(
    string Name,
    string? Symbol);
