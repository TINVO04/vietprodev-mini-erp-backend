namespace VietProDev.MiniERP.Api.Data.Entities;

public sealed class DailySummary
{
    public Guid Id { get; set; }

    public DateOnly SummaryDate { get; set; }

    public decimal Revenue { get; set; }

    public int PaymentCount { get; set; }

    public int ConfirmedSalesOrderCount { get; set; }

    public int LowStockProductCount { get; set; }

    public DateTimeOffset GeneratedAtUtc { get; set; }
}
