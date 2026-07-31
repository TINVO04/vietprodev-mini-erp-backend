namespace VietProDev.MiniERP.Api.Features.Jobs;

public sealed class DailySummaryJobOptions
{
    public const string SectionName = "Jobs:DailySummary";

    public bool Enabled { get; init; } = true;

    public TimeSpan RunAtUtc { get; init; } = TimeSpan.FromHours(1);
}
