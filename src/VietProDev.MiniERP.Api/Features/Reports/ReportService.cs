using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Features.Reports.Dtos;

namespace VietProDev.MiniERP.Api.Features.Reports;

public sealed class ReportService(
    AppDbContext dbContext,
    IOptions<ReportOptions> options) : IReportService
{
    private readonly decimal lowStockThreshold = options.Value.LowStockThreshold;

    public async Task<RevenueReportResponse> GetRevenueAsync(
        RevenueReportQuery query,
        CancellationToken cancellationToken = default)
    {
        var fromUtc = ToStartOfUtcDay(query.FromDate);
        var toExclusiveUtc = ToStartOfUtcDay(query.ToDate.AddDays(1));
        var payments = dbContext.Payments
            .AsNoTracking()
            .Where(payment =>
                payment.PaidAtUtc >= fromUtc &&
                payment.PaidAtUtc < toExclusiveUtc);

        var aggregates = await payments
            .GroupBy(payment => payment.PaidAtUtc.Date)
            .Select(group => new
            {
                Date = group.Key,
                Revenue = group.Sum(payment => payment.Amount),
                PaymentCount = group.Count(),
                PaidSalesOrderCount = group
                    .Select(payment => payment.SalesOrderId)
                    .Distinct()
                    .Count()
            })
            .OrderBy(aggregate => aggregate.Date)
            .ToListAsync(cancellationToken);

        var paidSalesOrderCount = await payments
            .Select(payment => payment.SalesOrderId)
            .Distinct()
            .CountAsync(cancellationToken);

        var aggregatesByDate = aggregates.ToDictionary(
            aggregate => DateOnly.FromDateTime(aggregate.Date));
        var dailyRevenue = new List<DailyRevenueResponse>(
            query.ToDate.DayNumber - query.FromDate.DayNumber + 1);

        for (var date = query.FromDate; date <= query.ToDate; date = date.AddDays(1))
        {
            if (aggregatesByDate.TryGetValue(date, out var aggregate))
            {
                dailyRevenue.Add(new DailyRevenueResponse(
                    date,
                    aggregate.Revenue,
                    aggregate.PaymentCount,
                    aggregate.PaidSalesOrderCount));
            }
            else
            {
                dailyRevenue.Add(new DailyRevenueResponse(date, 0, 0, 0));
            }
        }

        return new RevenueReportResponse(
            query.FromDate,
            query.ToDate,
            dailyRevenue.Sum(item => item.Revenue),
            dailyRevenue.Sum(item => item.PaymentCount),
            paidSalesOrderCount,
            dailyRevenue);
    }

    public async Task<IReadOnlyList<LowStockProductResponse>> GetLowStockAsync(
        CancellationToken cancellationToken = default) =>
        await dbContext.Products
            .AsNoTracking()
            .Where(product =>
                product.IsActive &&
                (product.Inventory == null ||
                    product.Inventory.Quantity <= lowStockThreshold))
            .OrderBy(product => product.Inventory == null ? 0 : product.Inventory.Quantity)
            .ThenBy(product => product.Sku)
            .ThenBy(product => product.Id)
            .Select(product => new LowStockProductResponse(
                product.Id,
                product.Sku,
                product.Name,
                product.UnitId,
                product.Unit.Name,
                product.Unit.Symbol,
                product.Inventory == null ? 0 : product.Inventory.Quantity,
                lowStockThreshold))
            .ToListAsync(cancellationToken);

    private static DateTimeOffset ToStartOfUtcDay(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
