using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VietProDev.MiniERP.Api.Features.Jobs;
using VietProDev.MiniERP.Api.Features.Jobs.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class DailySummaryBackgroundServiceTests
{
    [Fact]
    public async Task BackgroundService_FirstRunFails_ContinuesToNextScheduledRun()
    {
        var successfulRun = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new SequencedRunner(successfulRun);
        var schedule = new ImmediateThenBlockingSchedule(immediateRuns: 2);
        using var provider = new ServiceCollection()
            .AddScoped<IDailySummaryJobRunner>(_ => runner)
            .BuildServiceProvider();
        var service = new DailySummaryBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            schedule,
            Options.Create(new DailySummaryJobOptions { Enabled = true }));

        await service.StartAsync(CancellationToken.None);
        await successfulRun.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(2, runner.RunCount);
        Assert.True(schedule.CallCount >= 2);
    }

    [Fact]
    public async Task BackgroundService_Disabled_DoesNotScheduleOrRun()
    {
        var runner = new SequencedRunner(new TaskCompletionSource());
        var schedule = new ImmediateThenBlockingSchedule(immediateRuns: 1);
        using var provider = new ServiceCollection()
            .AddScoped<IDailySummaryJobRunner>(_ => runner)
            .BuildServiceProvider();
        var service = new DailySummaryBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            schedule,
            Options.Create(new DailySummaryJobOptions { Enabled = false }));

        await service.StartAsync(CancellationToken.None);
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(0, schedule.CallCount);
        Assert.Equal(0, runner.RunCount);
    }

    private sealed class SequencedRunner(TaskCompletionSource successfulRun) :
        IDailySummaryJobRunner
    {
        public int RunCount { get; private set; }

        public Task<DailySummaryResponse> RunAsync(
            CancellationToken cancellationToken = default)
        {
            RunCount++;
            if (RunCount == 1)
            {
                throw new InvalidOperationException("Expected first-run failure.");
            }

            successfulRun.TrySetResult();
            return Task.FromResult(new DailySummaryResponse(
                Guid.NewGuid(),
                new DateOnly(2026, 7, 31),
                0,
                0,
                0,
                0,
                DateTimeOffset.UtcNow));
        }
    }

    private sealed class ImmediateThenBlockingSchedule(int immediateRuns) :
        IDailySummaryJobSchedule
    {
        public int CallCount { get; private set; }

        public Task DelayUntilNextRunAsync(
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return CallCount <= immediateRuns
                ? Task.CompletedTask
                : Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
    }
}
