using VietProDev.MiniERP.Api.Features.Jobs.Dtos;

namespace VietProDev.MiniERP.Api.Features.Jobs;

public sealed class DailySummaryJobRunner(
    IDailySummaryService dailySummaryService,
    TimeProvider timeProvider,
    ILogger<DailySummaryJobRunner> logger) : IDailySummaryJobRunner
{
    public async Task<DailySummaryResponse> RunAsync(
        CancellationToken cancellationToken = default)
    {
        var summaryDate = DateOnly.FromDateTime(
            timeProvider.GetUtcNow().UtcDateTime.AddDays(-1));
        logger.LogInformation(
            "Daily summary job started for {SummaryDate}.",
            summaryDate);

        try
        {
            var summary = await dailySummaryService.GenerateAsync(
                summaryDate,
                cancellationToken);
            logger.LogInformation(
                "Daily summary job completed for {SummaryDate} with summary {SummaryId}.",
                summaryDate,
                summary.Id);

            return summary;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Daily summary job failed for {SummaryDate}.",
                summaryDate);
            throw;
        }
    }
}
