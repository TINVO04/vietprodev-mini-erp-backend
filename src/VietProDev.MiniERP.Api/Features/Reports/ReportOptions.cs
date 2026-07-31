namespace VietProDev.MiniERP.Api.Features.Reports;

public sealed class ReportOptions
{
    public const string SectionName = "Reports";
    public const decimal DefaultLowStockThreshold = 10m;
    public const decimal MaximumLowStockThreshold = 999_999_999_999_999.999m;

    public decimal LowStockThreshold { get; init; } = DefaultLowStockThreshold;
}
