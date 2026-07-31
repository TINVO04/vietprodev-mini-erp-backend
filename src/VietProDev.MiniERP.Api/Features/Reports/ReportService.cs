using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Features.Reports.Dtos;

namespace VietProDev.MiniERP.Api.Features.Reports;

public sealed class ReportService(
    AppDbContext dbContext,
    IOptions<ReportOptions> options,
    TimeProvider timeProvider) : IReportService
{
    public const string SalesExportContentType = "text/csv; charset=utf-8";

    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);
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

    public async Task<SalesReportExportResult> ExportSalesAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.SalesOrders
            .AsNoTracking()
            .OrderBy(order => order.OrderedAtUtc)
            .ThenBy(order => order.Id)
            .Select(order => new
            {
                order.OrderNumber,
                CustomerName = order.Customer.Name,
                order.Status,
                order.PaymentStatus,
                order.TotalAmount,
                order.OrderedAtUtc,
                order.ConfirmedAtUtc,
                order.CancelledAtUtc
            })
            .ToListAsync(cancellationToken);

        var csv = new StringBuilder();
        csv.Append(
            "OrderNumber,CustomerName,Status,PaymentStatus,TotalAmount," +
            "OrderedAtUtc,ConfirmedAtUtc,CancelledAtUtc\r\n");

        foreach (var row in rows)
        {
            AppendCsvRow(
                csv,
                row.OrderNumber,
                row.CustomerName,
                row.Status.ToString(),
                row.PaymentStatus.ToString(),
                row.TotalAmount.ToString("0.00", CultureInfo.InvariantCulture),
                FormatTimestamp(row.OrderedAtUtc),
                FormatTimestamp(row.ConfirmedAtUtc),
                FormatTimestamp(row.CancelledAtUtc));
        }

        var contentWithoutBom = Utf8WithBom.GetBytes(csv.ToString());
        var preamble = Utf8WithBom.GetPreamble();
        var content = new byte[preamble.Length + contentWithoutBom.Length];
        preamble.CopyTo(content, 0);
        contentWithoutBom.CopyTo(content, preamble.Length);
        var exportDate = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        return new SalesReportExportResult(
            content,
            SalesExportContentType,
            $"sales-report-{exportDate:yyyy-MM-dd}.csv");
    }

    private static void AppendCsvRow(StringBuilder csv, params string?[] values)
    {
        for (var index = 0; index < values.Length; index++)
        {
            if (index > 0)
            {
                csv.Append(',');
            }

            csv.Append(EscapeCsvValue(values[index]));
        }

        csv.Append("\r\n");
    }

    private static string EscapeCsvValue(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (!value.Contains(',') &&
            !value.Contains('"') &&
            !value.Contains('\r') &&
            !value.Contains('\n'))
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private static string FormatTimestamp(DateTimeOffset? value) =>
        value?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? string.Empty;

    private static DateTimeOffset ToStartOfUtcDay(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
