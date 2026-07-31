using VietProDev.MiniERP.Api.Features.Reports.Dtos;

namespace VietProDev.MiniERP.Api.Features.Reports;

public interface IReportService
{
    Task<RevenueReportResponse> GetRevenueAsync(
        RevenueReportQuery query,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LowStockProductResponse>> GetLowStockAsync(
        CancellationToken cancellationToken = default);

    Task<SalesReportExportResult> ExportSalesAsync(
        CancellationToken cancellationToken = default);
}
