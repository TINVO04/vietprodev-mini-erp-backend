using VietProDev.MiniERP.Api.Features.Jobs.Dtos;

namespace VietProDev.MiniERP.Api.Features.Jobs;

public interface IDailySummaryJobRunner
{
    Task<DailySummaryResponse> RunAsync(
        CancellationToken cancellationToken = default);
}
