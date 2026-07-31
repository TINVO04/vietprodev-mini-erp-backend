namespace VietProDev.MiniERP.Api.Features.Jobs.Dtos;

public sealed record DailySummaryResponse(
    Guid Id,
    DateOnly SummaryDate,
    decimal Revenue,
    int PaymentCount,
    int ConfirmedSalesOrderCount,
    int LowStockProductCount,
    DateTimeOffset GeneratedAtUtc);
