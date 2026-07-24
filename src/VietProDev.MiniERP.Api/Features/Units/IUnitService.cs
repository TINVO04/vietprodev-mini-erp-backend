using VietProDev.MiniERP.Api.Features.Units.Dtos;

namespace VietProDev.MiniERP.Api.Features.Units;

public interface IUnitService
{
    Task<UnitResponse> CreateAsync(
        CreateUnitRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UnitResponse>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<UnitResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<UnitResponse> UpdateAsync(
        Guid id,
        UpdateUnitRequest request,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
