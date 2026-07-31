using Microsoft.Extensions.Options;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Reports;
using VietProDev.MiniERP.Api.Features.Reports.Dtos;
using VietProDev.MiniERP.Api.Features.Reports.Validators;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class RevenueReportTests
{
    [Fact]
    public async Task Validator_MissingDates_IsInvalid()
    {
        var validator = new RevenueReportQueryValidator();

        var result = await validator.ValidateAsync(new RevenueReportQuery());

        Assert.Contains(result.Errors, error => error.PropertyName == "FromDate");
        Assert.Contains(result.Errors, error => error.PropertyName == "ToDate");
    }

    [Fact]
    public async Task Validator_ReversedDateRange_IsInvalid()
    {
        var validator = new RevenueReportQueryValidator();
        var query = new RevenueReportQuery(
            new DateOnly(2026, 7, 31),
            new DateOnly(2026, 7, 30));

        var result = await validator.ValidateAsync(query);

        Assert.Contains(result.Errors, error => error.PropertyName == "ToDate");
    }

    [Fact]
    public async Task Validator_RangeLongerThanMaximum_IsInvalid()
    {
        var validator = new RevenueReportQueryValidator();
        var query = new RevenueReportQuery(
            new DateOnly(2025, 1, 1),
            new DateOnly(2026, 1, 2));

        var result = await validator.ValidateAsync(query);

        Assert.Contains(
            result.Errors,
            error => error.ErrorMessage.Contains(
                RevenueReportQueryValidator.MaximumRangeDays.ToString(),
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetRevenueAsync_AggregatesInclusiveUtcDatesAndFillsEmptyDays()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var firstOrder = AddOrder(dbContext, "SO-REPORT-001");
        var secondOrder = AddOrder(dbContext, "SO-REPORT-002");
        AddPayment(dbContext, firstOrder, 10.25m, new DateTimeOffset(2026, 7, 29, 23, 59, 59, TimeSpan.Zero));
        AddPayment(dbContext, firstOrder, 20.50m, new DateTimeOffset(2026, 7, 30, 0, 0, 0, TimeSpan.Zero));
        AddPayment(dbContext, firstOrder, 4.25m, new DateTimeOffset(2026, 7, 30, 12, 0, 0, TimeSpan.Zero));
        AddPayment(dbContext, secondOrder, 30m, new DateTimeOffset(2026, 8, 1, 23, 59, 59, TimeSpan.Zero));
        AddPayment(dbContext, secondOrder, 99m, new DateTimeOffset(2026, 8, 2, 0, 0, 0, TimeSpan.Zero));
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.GetRevenueAsync(new RevenueReportQuery(
            new DateOnly(2026, 7, 30),
            new DateOnly(2026, 8, 1)));

        Assert.Equal(54.75m, result.TotalRevenue);
        Assert.Equal(3, result.PaymentCount);
        Assert.Equal(2, result.PaidSalesOrderCount);
        Assert.Collection(
            result.DailyRevenue,
            item =>
            {
                Assert.Equal(new DateOnly(2026, 7, 30), item.Date);
                Assert.Equal(24.75m, item.Revenue);
                Assert.Equal(2, item.PaymentCount);
                Assert.Equal(1, item.PaidSalesOrderCount);
            },
            item =>
            {
                Assert.Equal(new DateOnly(2026, 7, 31), item.Date);
                Assert.Equal(0, item.Revenue);
                Assert.Equal(0, item.PaymentCount);
                Assert.Equal(0, item.PaidSalesOrderCount);
            },
            item =>
            {
                Assert.Equal(new DateOnly(2026, 8, 1), item.Date);
                Assert.Equal(30m, item.Revenue);
                Assert.Equal(1, item.PaymentCount);
                Assert.Equal(1, item.PaidSalesOrderCount);
            });
    }

    [Fact]
    public async Task GetRevenueAsync_OrderPaidOnMultipleDays_CountsDistinctOrderOnceInTotal()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = AddOrder(dbContext, "SO-REPORT-003");
        AddPayment(dbContext, order, 10m, new DateTimeOffset(2026, 7, 30, 9, 0, 0, TimeSpan.Zero));
        AddPayment(dbContext, order, 20m, new DateTimeOffset(2026, 7, 31, 9, 0, 0, TimeSpan.Zero));
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.GetRevenueAsync(new RevenueReportQuery(
            new DateOnly(2026, 7, 30),
            new DateOnly(2026, 7, 31)));

        Assert.Equal(1, result.PaidSalesOrderCount);
        Assert.All(result.DailyRevenue, item => Assert.Equal(1, item.PaidSalesOrderCount));
    }

    private static ReportService CreateService(AppDbContext dbContext) =>
        new(dbContext, Options.Create(new ReportOptions()), TimeProvider.System);

    private static SalesOrder AddOrder(
        AppDbContext dbContext,
        string orderNumber)
    {
        var now = DateTimeOffset.UtcNow;
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Name = $"Customer {orderNumber}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var order = new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = orderNumber,
            Customer = customer,
            Status = SalesOrderStatus.Confirmed,
            PaymentStatus = PaymentStatus.Partial,
            TotalAmount = 100,
            OrderedAtUtc = now,
            ConfirmedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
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
}
