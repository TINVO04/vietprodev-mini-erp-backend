using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Jobs;
using VietProDev.MiniERP.Api.Features.Reports;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class DailySummaryServiceTests
{
    private static readonly DateTimeOffset GeneratedAtUtc =
        new(2026, 8, 1, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GenerateAsync_AggregatesUtcDayAndPersistsSummary()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var summaryDate = new DateOnly(2026, 7, 31);
        var firstOrder = AddOrder(
            dbContext,
            "SO-SUMMARY-001",
            new DateTimeOffset(2026, 7, 31, 0, 0, 0, TimeSpan.Zero));
        var secondOrder = AddOrder(
            dbContext,
            "SO-SUMMARY-002",
            new DateTimeOffset(2026, 7, 31, 23, 59, 59, TimeSpan.Zero));
        AddOrder(
            dbContext,
            "SO-SUMMARY-OUTSIDE",
            new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));
        AddPayment(dbContext, firstOrder, 10m, new DateTimeOffset(2026, 7, 31, 0, 0, 0, TimeSpan.Zero));
        AddPayment(dbContext, firstOrder, 20m, new DateTimeOffset(2026, 7, 31, 12, 0, 0, TimeSpan.Zero));
        AddPayment(dbContext, secondOrder, 30m, new DateTimeOffset(2026, 7, 31, 23, 59, 59, TimeSpan.Zero));
        AddPayment(dbContext, secondOrder, 40m, new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));
        var fixture = AddProductFixture(dbContext);
        AddProduct(dbContext, fixture, "SUMMARY-MISSING", true, null);
        AddProduct(dbContext, fixture, "SUMMARY-LOW", true, 10m);
        AddProduct(dbContext, fixture, "SUMMARY-HIGH", true, 10.001m);
        AddProduct(dbContext, fixture, "SUMMARY-INACTIVE", false, 1m);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext, threshold: 10m);

        var result = await service.GenerateAsync(summaryDate);

        Assert.Equal(summaryDate, result.SummaryDate);
        Assert.Equal(60m, result.Revenue);
        Assert.Equal(3, result.PaymentCount);
        Assert.Equal(2, result.ConfirmedSalesOrderCount);
        Assert.Equal(2, result.LowStockProductCount);
        Assert.Equal(GeneratedAtUtc, result.GeneratedAtUtc);
        var persisted = await dbContext.DailySummaries.SingleAsync();
        Assert.Equal(result.Id, persisted.Id);
        Assert.Equal(60m, persisted.Revenue);
    }

    [Fact]
    public async Task GenerateAsync_RepeatedRun_UpdatesExistingRowWithoutDuplicate()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var summaryDate = new DateOnly(2026, 7, 31);
        var order = AddOrder(
            dbContext,
            "SO-SUMMARY-RERUN",
            new DateTimeOffset(2026, 7, 31, 8, 0, 0, TimeSpan.Zero));
        AddPayment(dbContext, order, 10m, new DateTimeOffset(2026, 7, 31, 9, 0, 0, TimeSpan.Zero));
        await dbContext.SaveChangesAsync();
        var firstService = CreateService(
            dbContext,
            threshold: 10m,
            generatedAtUtc: GeneratedAtUtc);
        var firstResult = await firstService.GenerateAsync(summaryDate);
        AddPayment(dbContext, order, 15m, new DateTimeOffset(2026, 7, 31, 10, 0, 0, TimeSpan.Zero));
        await dbContext.SaveChangesAsync();
        var secondGeneratedAtUtc = GeneratedAtUtc.AddHours(1);
        var secondService = CreateService(
            dbContext,
            threshold: 10m,
            generatedAtUtc: secondGeneratedAtUtc);

        var secondResult = await secondService.GenerateAsync(summaryDate);

        Assert.Equal(firstResult.Id, secondResult.Id);
        Assert.Equal(25m, secondResult.Revenue);
        Assert.Equal(2, secondResult.PaymentCount);
        Assert.Equal(secondGeneratedAtUtc, secondResult.GeneratedAtUtc);
        Assert.Equal(1, await dbContext.DailySummaries.CountAsync());
    }

    [Fact]
    public async Task GenerateAsync_NoBusinessData_PersistsZeroSummary()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext, threshold: 10m);

        var result = await service.GenerateAsync(new DateOnly(2026, 7, 31));

        Assert.Equal(0m, result.Revenue);
        Assert.Equal(0, result.PaymentCount);
        Assert.Equal(0, result.ConfirmedSalesOrderCount);
        Assert.Equal(0, result.LowStockProductCount);
        Assert.Equal(1, await dbContext.DailySummaries.CountAsync());
    }

    private static DailySummaryService CreateService(
        AppDbContext dbContext,
        decimal threshold,
        DateTimeOffset? generatedAtUtc = null) =>
        new(
            dbContext,
            Options.Create(new ReportOptions
            {
                LowStockThreshold = threshold
            }),
            new FixedTimeProvider(generatedAtUtc ?? GeneratedAtUtc));

    private static SalesOrder AddOrder(
        AppDbContext dbContext,
        string orderNumber,
        DateTimeOffset confirmedAtUtc)
    {
        var order = new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = orderNumber,
            Customer = new Customer
            {
                Id = Guid.NewGuid(),
                Name = $"Customer {orderNumber}",
                IsActive = true,
                CreatedAtUtc = confirmedAtUtc,
                UpdatedAtUtc = confirmedAtUtc
            },
            Status = SalesOrderStatus.Confirmed,
            PaymentStatus = PaymentStatus.Partial,
            TotalAmount = 100,
            OrderedAtUtc = confirmedAtUtc,
            ConfirmedAtUtc = confirmedAtUtc,
            CreatedAtUtc = confirmedAtUtc,
            UpdatedAtUtc = confirmedAtUtc
        };

        dbContext.SalesOrders.Add(order);
        return order;
    }

    private static void AddPayment(
        AppDbContext dbContext,
        SalesOrder order,
        decimal amount,
        DateTimeOffset paidAtUtc)
    {
        dbContext.Payments.Add(new Payment
        {
            Id = Guid.NewGuid(),
            SalesOrder = order,
            Amount = amount,
            Method = PaymentMethod.Cash,
            PaidAtUtc = paidAtUtc,
            CreatedAtUtc = paidAtUtc
        });
    }

    private static ProductFixture AddProductFixture(AppDbContext dbContext)
    {
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Summary category {Guid.NewGuid():N}",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = "Piece",
            Symbol = "pc",
            IsActive = true
        };

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        return new ProductFixture(category, unit);
    }

    private static void AddProduct(
        AppDbContext dbContext,
        ProductFixture fixture,
        string sku,
        bool isActive,
        decimal? quantity)
    {
        var now = DateTimeOffset.UtcNow;
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = $"Product {sku}",
            Sku = sku,
            CostPrice = 1,
            SellingPrice = 2,
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Category = fixture.Category,
            Unit = fixture.Unit
        };

        dbContext.Products.Add(product);
        if (quantity.HasValue)
        {
            dbContext.Inventory.Add(new Inventory
            {
                Id = Guid.NewGuid(),
                Product = product,
                Quantity = quantity.Value,
                UpdatedAtUtc = now
            });
        }
    }

    private sealed record ProductFixture(Category Category, Unit Unit);

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
