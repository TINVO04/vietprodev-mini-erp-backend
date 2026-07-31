namespace VietProDev.MiniERP.Api.Features.Reports.Dtos;

public sealed record RevenueReportResponse(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalRevenue,
    int PaymentCount,
    int PaidSalesOrderCount,
    IReadOnlyList<DailyRevenueResponse> DailyRevenue);
