using VietProDev.MiniERP.Api.Features.Jobs.Dtos;

namespace VietProDev.MiniERP.Api.Features.Jobs;

public interface IDailySummaryService
{
    Task<DailySummaryResponse> GenerateAsync(
        DateOnly summaryDate,
        CancellationToken cancellationToken = default);
}
