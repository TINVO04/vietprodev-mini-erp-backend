namespace VietProDev.MiniERP.Api.Features.Reports.Dtos;

public sealed record RevenueReportQuery(
    DateOnly FromDate = default,
    DateOnly ToDate = default);
