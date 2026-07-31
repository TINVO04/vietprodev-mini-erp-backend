namespace VietProDev.MiniERP.Api.Features.Reports.Dtos;

public sealed record DailyRevenueResponse(
    DateOnly Date,
    decimal Revenue,
    int PaymentCount,
    int PaidSalesOrderCount);
