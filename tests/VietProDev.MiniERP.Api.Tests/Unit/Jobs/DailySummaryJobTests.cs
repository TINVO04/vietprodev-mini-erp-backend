using Microsoft.Extensions.Logging;
using VietProDev.MiniERP.Api.Features.Jobs;
using VietProDev.MiniERP.Api.Features.Jobs.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class DailySummaryJobTests
{
    [Fact]
    public void Options_Defaults_EnableJobAtOneUtc()
    {
        var options = new DailySummaryJobOptions();

        Assert.True(options.Enabled);
        Assert.Equal(TimeSpan.FromHours(1), options.RunAtUtc);
    }

    [Theory]
    [InlineData("2026-07-31T00:30:00+00:00", "2026-07-31T01:00:00+00:00")]
    [InlineData("2026-07-31T01:00:00+00:00", "2026-08-01T01:00:00+00:00")]
    [InlineData("2026-07-31T12:00:00+07:00", "2026-08-01T01:00:00+00:00")]
    public void CalculateNextRunUtc_UsesUtcDailyBoundary(
        string now,
        string expected)
    {
        var nowUtc = DateTimeOffset.Parse(now);
        var expectedUtc = DateTimeOffset.Parse(expected);

        var result = DailySummaryJobSchedule.CalculateNextRunUtc(
            nowUtc,
            TimeSpan.FromHours(1));

        Assert.Equal(expectedUtc, result);
    }

    [Fact]
    public async Task RunAsync_UsesPreviousUtcDateAndLogsStartAndSuccess()
    {
        var generatedAtUtc = new DateTimeOffset(2026, 8, 1, 0, 30, 0, TimeSpan.Zero);
        var expectedDate = new DateOnly(2026, 7, 31);
        var response = CreateResponse(expectedDate, generatedAtUtc);
        var service = new StubDailySummaryService((date, _) =>
        {
            Assert.Equal(expectedDate, date);
            return Task.FromResult(response);
        });
        var logger = new ListLogger<DailySummaryJobRunner>();
        var runner = new DailySummaryJobRunner(
            service,
            new FixedTimeProvider(generatedAtUtc),
            logger);

        var result = await runner.RunAsync();

        Assert.Same(response, result);
        Assert.Collection(
            logger.Entries,
            entry =>
            {
                Assert.Equal(LogLevel.Information, entry.Level);
                Assert.Contains("started", entry.Message, StringComparison.OrdinalIgnoreCase);
            },
            entry =>
            {
                Assert.Equal(LogLevel.Information, entry.Level);
                Assert.Contains("completed", entry.Message, StringComparison.OrdinalIgnoreCase);
            });
    }

    [Fact]
    public async Task RunAsync_ServiceFailure_LogsErrorAndRethrows()
    {
        var expectedException = new InvalidOperationException("database unavailable");
        var service = new StubDailySummaryService((_, _) =>
            Task.FromException<DailySummaryResponse>(expectedException));
        var logger = new ListLogger<DailySummaryJobRunner>();
        var runner = new DailySummaryJobRunner(
            service,
            new FixedTimeProvider(new DateTimeOffset(2026, 8, 1, 1, 0, 0, TimeSpan.Zero)),
            logger);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.RunAsync());

        Assert.Same(expectedException, exception);
        var error = Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Same(expectedException, error.Exception);
        Assert.Contains("failed", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RunAsync_ShutdownCancellation_DoesNotLogError()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();
        var service = new StubDailySummaryService((_, token) =>
            Task.FromCanceled<DailySummaryResponse>(token));
        var logger = new ListLogger<DailySummaryJobRunner>();
        var runner = new DailySummaryJobRunner(
            service,
            new FixedTimeProvider(new DateTimeOffset(2026, 8, 1, 1, 0, 0, TimeSpan.Zero)),
            logger);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => runner.RunAsync(cancellationTokenSource.Token));

        Assert.DoesNotContain(logger.Entries, entry => entry.Level == LogLevel.Error);
    }

    private static DailySummaryResponse CreateResponse(
        DateOnly summaryDate,
        DateTimeOffset generatedAtUtc) =>
        new(
            Guid.NewGuid(),
            summaryDate,
            100m,
            2,
            1,
            3,
            generatedAtUtc);

    private sealed class StubDailySummaryService(
        Func<DateOnly, CancellationToken, Task<DailySummaryResponse>> handler) :
        IDailySummaryService
    {
        public Task<DailySummaryResponse> GenerateAsync(
            DateOnly summaryDate,
            CancellationToken cancellationToken = default) =>
            handler(summaryDate, cancellationToken);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
        }
    }

    private sealed record LogEntry(
        LogLevel Level,
        string Message,
        Exception? Exception);
}
