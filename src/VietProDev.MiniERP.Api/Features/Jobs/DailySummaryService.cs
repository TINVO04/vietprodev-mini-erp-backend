using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Jobs.Dtos;
using VietProDev.MiniERP.Api.Features.Reports;

namespace VietProDev.MiniERP.Api.Features.Jobs;

public sealed class DailySummaryService(
    AppDbContext dbContext,
    IOptions<ReportOptions> reportOptions,
    TimeProvider timeProvider) : IDailySummaryService
{
    private const string SummaryDateUniqueIndex = "ux_daily_summaries_summary_date";
    private readonly decimal lowStockThreshold = reportOptions.Value.LowStockThreshold;

    public async Task<DailySummaryResponse> GenerateAsync(
        DateOnly summaryDate,
        CancellationToken cancellationToken = default)
    {
        var fromUtc = ToStartOfUtcDay(summaryDate);
        var toExclusiveUtc = ToStartOfUtcDay(summaryDate.AddDays(1));
        var payments = dbContext.Payments
            .AsNoTracking()
            .Where(payment =>
                payment.PaidAtUtc >= fromUtc &&
                payment.PaidAtUtc < toExclusiveUtc);

        var revenue = await payments.SumAsync(
            payment => payment.Amount,
            cancellationToken);
        var paymentCount = await payments.CountAsync(cancellationToken);
        var confirmedSalesOrderCount = await dbContext.SalesOrders
            .AsNoTracking()
            .CountAsync(
                order =>
                    order.ConfirmedAtUtc >= fromUtc &&
                    order.ConfirmedAtUtc < toExclusiveUtc,
                cancellationToken);
        var lowStockProductCount = await dbContext.Products
            .AsNoTracking()
            .CountAsync(
                product =>
                    product.IsActive &&
                    (product.Inventory == null ||
                        product.Inventory.Quantity <= lowStockThreshold),
                cancellationToken);
        var generatedAtUtc = timeProvider.GetUtcNow();

        var summary = await dbContext.DailySummaries
            .SingleOrDefaultAsync(
                candidate => candidate.SummaryDate == summaryDate,
                cancellationToken);

        if (summary is null)
        {
            summary = new DailySummary
            {
                Id = Guid.NewGuid(),
                SummaryDate = summaryDate
            };
            dbContext.DailySummaries.Add(summary);
        }

        ApplyAggregates(
            summary,
            revenue,
            paymentCount,
            confirmedSalesOrderCount,
            lowStockProductCount,
            generatedAtUtc);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: SummaryDateUniqueIndex
            })
        {
            dbContext.ChangeTracker.Clear();
            summary = await dbContext.DailySummaries
                .SingleAsync(
                    candidate => candidate.SummaryDate == summaryDate,
                    cancellationToken);
            ApplyAggregates(
                summary,
                revenue,
                paymentCount,
                confirmedSalesOrderCount,
                lowStockProductCount,
                generatedAtUtc);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return MapToResponse(summary);
    }

    private static void ApplyAggregates(
        DailySummary summary,
        decimal revenue,
        int paymentCount,
        int confirmedSalesOrderCount,
        int lowStockProductCount,
        DateTimeOffset generatedAtUtc)
    {
        summary.Revenue = revenue;
        summary.PaymentCount = paymentCount;
        summary.ConfirmedSalesOrderCount = confirmedSalesOrderCount;
        summary.LowStockProductCount = lowStockProductCount;
        summary.GeneratedAtUtc = generatedAtUtc;
    }

    private static DailySummaryResponse MapToResponse(DailySummary summary) =>
        new(
            summary.Id,
            summary.SummaryDate,
            summary.Revenue,
            summary.PaymentCount,
            summary.ConfirmedSalesOrderCount,
            summary.LowStockProductCount,
            summary.GeneratedAtUtc);

    private static DateTimeOffset ToStartOfUtcDay(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
