using System.Text;
using Microsoft.Extensions.Options;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Reports;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class SalesReportExportTests
{
    private static readonly DateTimeOffset ExportedAtUtc =
        new(2026, 7, 31, 6, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExportSalesAsync_EmptyData_ReturnsBomHeaderAndUtcFileName()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var result = await service.ExportSalesAsync();

        Assert.Equal(ReportService.SalesExportContentType, result.ContentType);
        Assert.Equal("sales-report-2026-07-31.csv", result.FileName);
        AssertUtf8Bom(result.Content);
        Assert.Equal(
            "OrderNumber,CustomerName,Status,PaymentStatus,TotalAmount," +
            "OrderedAtUtc,ConfirmedAtUtc,CancelledAtUtc\r\n",
            DecodeWithoutBom(result.Content));
    }

    [Fact]
    public async Task ExportSalesAsync_FormatsAndEscapesRowsInStableOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        AddOrder(
            dbContext,
            "SO-SECOND",
            "Customer normal",
            SalesOrderStatus.Draft,
            PaymentStatus.Unpaid,
            1.2m,
            new DateTimeOffset(2026, 7, 31, 8, 30, 0, TimeSpan.FromHours(7)),
            null,
            null);
        AddOrder(
            dbContext,
            "SO-\"FIRST\"",
            "Customer, \"quoted\"\r\nnext line",
            SalesOrderStatus.Confirmed,
            PaymentStatus.Partial,
            1234.50m,
            new DateTimeOffset(2026, 7, 30, 23, 59, 59, TimeSpan.FromHours(7)),
            new DateTimeOffset(2026, 7, 31, 0, 0, 0, TimeSpan.Zero),
            null);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.ExportSalesAsync();
        var csv = DecodeWithoutBom(result.Content);

        Assert.Equal(
            "OrderNumber,CustomerName,Status,PaymentStatus,TotalAmount," +
            "OrderedAtUtc,ConfirmedAtUtc,CancelledAtUtc\r\n" +
            "\"SO-\"\"FIRST\"\"\",\"Customer, \"\"quoted\"\"\r\nnext line\"," +
            "Confirmed,Partial,1234.50,2026-07-30T16:59:59.0000000+00:00," +
            "2026-07-31T00:00:00.0000000+00:00,\r\n" +
            "SO-SECOND,Customer normal,Draft,Unpaid,1.20," +
            "2026-07-31T01:30:00.0000000+00:00,,\r\n",
            csv);
    }

    private static ReportService CreateService(AppDbContext dbContext) =>
        new(
            dbContext,
            Options.Create(new ReportOptions()),
            new FixedTimeProvider(ExportedAtUtc));

    private static void AddOrder(
        AppDbContext dbContext,
        string orderNumber,
        string customerName,
        SalesOrderStatus status,
        PaymentStatus paymentStatus,
        decimal totalAmount,
        DateTimeOffset orderedAtUtc,
        DateTimeOffset? confirmedAtUtc,
        DateTimeOffset? cancelledAtUtc)
    {
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Name = customerName,
            IsActive = true,
            CreatedAtUtc = orderedAtUtc,
            UpdatedAtUtc = orderedAtUtc
        };
        dbContext.SalesOrders.Add(new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = orderNumber,
            Customer = customer,
            Status = status,
            PaymentStatus = paymentStatus,
            TotalAmount = totalAmount,
            OrderedAtUtc = orderedAtUtc,
            ConfirmedAtUtc = confirmedAtUtc,
            CancelledAtUtc = cancelledAtUtc,
            CreatedAtUtc = orderedAtUtc,
            UpdatedAtUtc = orderedAtUtc
        });
    }

    private static void AssertUtf8Bom(byte[] content)
    {
        byte[] preamble = [0xEF, 0xBB, 0xBF];
        Assert.True(content.Length >= preamble.Length);
        Assert.Equal(preamble, content[..preamble.Length]);
    }

    private static string DecodeWithoutBom(byte[] content)
    {
        const int preambleLength = 3;
        return Encoding.UTF8.GetString(content, preambleLength, content.Length - preambleLength);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
