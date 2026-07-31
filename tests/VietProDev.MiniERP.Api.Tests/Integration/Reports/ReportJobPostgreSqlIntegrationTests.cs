using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Jobs;
using VietProDev.MiniERP.Api.Features.Reports;
using VietProDev.MiniERP.Api.Features.Reports.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Reports;

public sealed class ReportJobPostgreSqlIntegrationTests
{
    private const string ConnectionStringEnvironmentVariable =
        "InventoryIntegrationTests__ConnectionString";

    [PostgreSqlFact]
    public async Task ReportQueries_TranslateAndReturnUtcBoundariesLowStockAndCsv()
    {
        var fixture = CreateFixture();
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();
        await CleanupAsync(dbContext, fixture);
        await SeedAsync(dbContext, fixture);

        try
        {
            var service = new ReportService(
                dbContext,
                Options.Create(new ReportOptions { LowStockThreshold = 10m }),
                TimeProvider.System);

            var revenue = await service.GetRevenueAsync(new RevenueReportQuery(
                fixture.ReportDate,
                fixture.ReportDate));
            var lowStock = await service.GetLowStockAsync();
            var export = await service.ExportSalesAsync();
            var csv = Encoding.UTF8.GetString(export.Content, 3, export.Content.Length - 3);

            Assert.Equal(30m, revenue.TotalRevenue);
            Assert.Equal(2, revenue.PaymentCount);
            Assert.Equal(1, revenue.PaidSalesOrderCount);
            var dailyRevenue = Assert.Single(revenue.DailyRevenue);
            Assert.Equal(fixture.ReportDate, dailyRevenue.Date);
            Assert.Equal(30m, dailyRevenue.Revenue);
            Assert.Contains(lowStock, item =>
                item.ProductId == fixture.MissingInventoryProductId &&
                item.CurrentQuantity == 0m);
            Assert.Contains(lowStock, item =>
                item.ProductId == fixture.ThresholdProductId &&
                item.CurrentQuantity == 10m);
            Assert.DoesNotContain(lowStock, item => item.ProductId == fixture.AboveThresholdProductId);
            Assert.Equal(ReportService.SalesExportContentType, export.ContentType);
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, export.Content[..3]);
            Assert.Contains(fixture.OrderNumber, csv, StringComparison.Ordinal);
        }
        finally
        {
            await CleanupAsync(dbContext, fixture);
        }
    }

    [PostgreSqlFact]
    public async Task DailySummary_RerunUsesUniqueDateAndUpdatesSingleRow()
    {
        var fixture = CreateFixture();
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();
        await CleanupAsync(dbContext, fixture);
        await SeedAsync(dbContext, fixture);

        try
        {
            var firstGeneratedAt = new DateTimeOffset(2042, 3, 16, 1, 0, 0, TimeSpan.Zero);
            var firstService = CreateDailySummaryService(dbContext, firstGeneratedAt);
            var first = await firstService.GenerateAsync(fixture.ReportDate);

            dbContext.Payments.Add(new Payment
            {
                Id = fixture.AdditionalPaymentId,
                SalesOrderId = fixture.SalesOrderId,
                Amount = 5m,
                Method = PaymentMethod.Cash,
                PaidAtUtc = ToUtc(fixture.ReportDate, 18, 0, 0),
                CreatedAtUtc = ToUtc(fixture.ReportDate, 18, 0, 0)
            });
            await dbContext.SaveChangesAsync();

            var secondGeneratedAt = firstGeneratedAt.AddHours(1);
            var secondService = CreateDailySummaryService(dbContext, secondGeneratedAt);
            var second = await secondService.GenerateAsync(fixture.ReportDate);

            Assert.Equal(first.Id, second.Id);
            Assert.Equal(35m, second.Revenue);
            Assert.Equal(3, second.PaymentCount);
            Assert.Equal(secondGeneratedAt, second.GeneratedAtUtc);
            Assert.Equal(
                1,
                await dbContext.DailySummaries.CountAsync(summary =>
                    summary.SummaryDate == fixture.ReportDate));

            await using var command = dbContext.Database.GetDbConnection().CreateCommand();
            command.CommandText =
                """
                SELECT COUNT(*)
                FROM pg_indexes
                WHERE schemaname = current_schema()
                  AND tablename = 'daily_summaries'
                  AND indexname = 'ux_daily_summaries_summary_date';
                """;
            await dbContext.Database.OpenConnectionAsync();
            var indexCount = Convert.ToInt32(await command.ExecuteScalarAsync());
            Assert.Equal(1, indexCount);
        }
        finally
        {
            await CleanupAsync(dbContext, fixture);
        }
    }

    private static DailySummaryService CreateDailySummaryService(
        AppDbContext dbContext,
        DateTimeOffset generatedAtUtc) =>
        new(
            dbContext,
            Options.Create(new ReportOptions { LowStockThreshold = 10m }),
            new FixedTimeProvider(generatedAtUtc));

    private static ReportFixture CreateFixture()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var dayOffset = Math.Abs(suffix.GetHashCode()) % 300;
        var reportDate = new DateOnly(2042, 1, 1).AddDays(dayOffset);

        return new ReportFixture(
            reportDate,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            $"SO-PG-REPORT-{suffix}",
            $"PG Report Customer {suffix}",
            $"PG Report Category {suffix}",
            $"PG Report Unit {suffix}",
            $"PG-MISSING-{suffix}",
            $"PG-THRESHOLD-{suffix}",
            $"PG-ABOVE-{suffix}");
    }

    private static async Task SeedAsync(AppDbContext dbContext, ReportFixture fixture)
    {
        var orderedAtUtc = ToUtc(fixture.ReportDate, 8, 0, 0);
        dbContext.Customers.Add(new Customer
        {
            Id = fixture.CustomerId,
            Name = fixture.CustomerName,
            IsActive = true,
            CreatedAtUtc = orderedAtUtc,
            UpdatedAtUtc = orderedAtUtc
        });
        dbContext.Categories.Add(new Category
        {
            Id = fixture.CategoryId,
            Name = fixture.CategoryName,
            IsActive = true
        });
        dbContext.Units.Add(new Unit
        {
            Id = fixture.UnitId,
            Name = fixture.UnitName,
            Symbol = "pg",
            IsActive = true
        });
        dbContext.SalesOrders.Add(new SalesOrder
        {
            Id = fixture.SalesOrderId,
            OrderNumber = fixture.OrderNumber,
            CustomerId = fixture.CustomerId,
            Status = SalesOrderStatus.Confirmed,
            PaymentStatus = PaymentStatus.Partial,
            TotalAmount = 100m,
            OrderedAtUtc = orderedAtUtc,
            ConfirmedAtUtc = orderedAtUtc,
            CreatedAtUtc = orderedAtUtc,
            UpdatedAtUtc = orderedAtUtc
        });
        dbContext.Payments.AddRange(
            new Payment
            {
                Id = fixture.FirstPaymentId,
                SalesOrderId = fixture.SalesOrderId,
                Amount = 10m,
                Method = PaymentMethod.Cash,
                PaidAtUtc = ToUtc(fixture.ReportDate, 0, 0, 0),
                CreatedAtUtc = ToUtc(fixture.ReportDate, 0, 0, 0)
            },
            new Payment
            {
                Id = fixture.SecondPaymentId,
                SalesOrderId = fixture.SalesOrderId,
                Amount = 20m,
                Method = PaymentMethod.BankTransfer,
                PaidAtUtc = ToUtc(fixture.ReportDate, 23, 59, 59),
                CreatedAtUtc = ToUtc(fixture.ReportDate, 23, 59, 59)
            });
        AddProduct(dbContext, fixture, fixture.MissingInventoryProductId, fixture.MissingInventorySku, null);
        AddProduct(dbContext, fixture, fixture.ThresholdProductId, fixture.ThresholdSku, 10m);
        AddProduct(dbContext, fixture, fixture.AboveThresholdProductId, fixture.AboveThresholdSku, 10.001m);
        await dbContext.SaveChangesAsync();
    }

    private static void AddProduct(
        AppDbContext dbContext,
        ReportFixture fixture,
        Guid productId,
        string sku,
        decimal? quantity)
    {
        var now = ToUtc(fixture.ReportDate, 8, 0, 0);
        dbContext.Products.Add(new Product
        {
            Id = productId,
            Name = $"Product {sku}",
            Sku = sku,
            CostPrice = 1m,
            SellingPrice = 2m,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            CategoryId = fixture.CategoryId,
            UnitId = fixture.UnitId
        });

        if (quantity.HasValue)
        {
            dbContext.Inventory.Add(new Inventory
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                Quantity = quantity.Value,
                UpdatedAtUtc = now
            });
        }
    }

    private static async Task CleanupAsync(AppDbContext dbContext, ReportFixture fixture)
    {
        dbContext.ChangeTracker.Clear();
        await dbContext.DailySummaries
            .Where(summary => summary.SummaryDate == fixture.ReportDate)
            .ExecuteDeleteAsync();
        await dbContext.Payments
            .Where(payment => payment.SalesOrderId == fixture.SalesOrderId)
            .ExecuteDeleteAsync();
        await dbContext.SalesOrders
            .Where(order => order.Id == fixture.SalesOrderId)
            .ExecuteDeleteAsync();
        await dbContext.Inventory
            .Where(inventory =>
                inventory.ProductId == fixture.MissingInventoryProductId ||
                inventory.ProductId == fixture.ThresholdProductId ||
                inventory.ProductId == fixture.AboveThresholdProductId)
            .ExecuteDeleteAsync();
        await dbContext.Products
            .Where(product =>
                product.Id == fixture.MissingInventoryProductId ||
                product.Id == fixture.ThresholdProductId ||
                product.Id == fixture.AboveThresholdProductId)
            .ExecuteDeleteAsync();
        await dbContext.Customers
            .Where(customer => customer.Id == fixture.CustomerId)
            .ExecuteDeleteAsync();
        await dbContext.Categories
            .Where(category => category.Id == fixture.CategoryId)
            .ExecuteDeleteAsync();
        await dbContext.Units
            .Where(unit => unit.Id == fixture.UnitId)
            .ExecuteDeleteAsync();
    }

    private static DateTimeOffset ToUtc(
        DateOnly date,
        int hour,
        int minute,
        int second) =>
        new(date.ToDateTime(new TimeOnly(hour, minute, second)), TimeSpan.Zero);

    private static AppDbContext CreateDbContext()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            ConnectionStringEnvironmentVariable)
            ?? throw new InvalidOperationException(
                $"Environment variable '{ConnectionStringEnvironmentVariable}' is not configured.");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new AppDbContext(options);
    }

    private sealed record ReportFixture(
        DateOnly ReportDate,
        Guid CustomerId,
        Guid CategoryId,
        Guid UnitId,
        Guid SalesOrderId,
        Guid FirstPaymentId,
        Guid SecondPaymentId,
        Guid AdditionalPaymentId,
        Guid MissingInventoryProductId,
        Guid ThresholdProductId,
        Guid AboveThresholdProductId,
        string OrderNumber,
        string CustomerName,
        string CategoryName,
        string UnitName,
        string MissingInventorySku,
        string ThresholdSku,
        string AboveThresholdSku);

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(
                    ConnectionStringEnvironmentVariable)))
            {
                Skip = $"Set '{ConnectionStringEnvironmentVariable}' to run PostgreSQL integration tests.";
            }
        }
    }
}
