using Microsoft.Extensions.Options;

namespace VietProDev.MiniERP.Api.Features.Jobs;

public sealed class DailySummaryBackgroundService(
    IServiceScopeFactory scopeFactory,
    IDailySummaryJobSchedule schedule,
    IOptions<DailySummaryJobOptions> options) : BackgroundService
{
    private readonly bool enabled = options.Value.Enabled;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await schedule.DelayUntilNextRunAsync(stoppingToken);

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var runner = scope.ServiceProvider.GetRequiredService<IDailySummaryJobRunner>();
                await runner.RunAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                // The scoped runner records the failure. Continue to the next scheduled run.
            }
        }
    }
}
