using Microsoft.Extensions.Options;

namespace VietProDev.MiniERP.Api.Features.Jobs;

public sealed class DailySummaryJobSchedule(
    IOptions<DailySummaryJobOptions> options,
    TimeProvider timeProvider) : IDailySummaryJobSchedule
{
    private readonly TimeSpan runAtUtc = options.Value.RunAtUtc;

    public Task DelayUntilNextRunAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var nextRunUtc = CalculateNextRunUtc(nowUtc, runAtUtc);

        return Task.Delay(nextRunUtc - nowUtc, timeProvider, cancellationToken);
    }

    public static DateTimeOffset CalculateNextRunUtc(
        DateTimeOffset nowUtc,
        TimeSpan runAtUtc)
    {
        var nextRunUtc = new DateTimeOffset(
            nowUtc.UtcDateTime.Date,
            TimeSpan.Zero).Add(runAtUtc);

        return nextRunUtc <= nowUtc
            ? nextRunUtc.AddDays(1)
            : nextRunUtc;
    }
}
