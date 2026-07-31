namespace VietProDev.MiniERP.Api.Features.Jobs;

public interface IDailySummaryJobSchedule
{
    Task DelayUntilNextRunAsync(CancellationToken cancellationToken = default);
}
