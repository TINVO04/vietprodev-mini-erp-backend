using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Reports.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Reports;

public sealed class RevenueReportApiTests
{
    [Fact]
    public async Task GetRevenue_WithoutToken_ReturnsUnifiedUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(
            "/api/reports/revenue?fromDate=2026-07-30&toDate=2026-07-31");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Equal(
            "Authentication is required or the access token is invalid.",
            body.Message);
    }

    [Fact]
    public async Task GetRevenue_StaffRole_ReturnsUnifiedForbidden()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Staff);

        var response = await client.GetAsync(
            "/api/reports/revenue?fromDate=2026-07-30&toDate=2026-07-31");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Equal("You do not have permission to access this resource.", body.Message);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Manager)]
    [InlineData(SystemRoles.Accountant)]
    public async Task GetRevenue_AllowedRole_ReturnsOk(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.GetAsync(
            "/api/reports/revenue?fromDate=2026-07-30&toDate=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?fromDate=2026-07-30")]
    [InlineData("?toDate=2026-07-31")]
    [InlineData("?fromDate=2026-08-01&toDate=2026-07-31")]
    [InlineData("?fromDate=invalid&toDate=2026-07-31")]
    public async Task GetRevenue_InvalidQuery_ReturnsUnifiedBadRequest(string queryString)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Accountant);

        var response = await client.GetAsync($"/api/reports/revenue{queryString}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Equal("One or more validation errors occurred.", body.Message);
        Assert.NotNull(body.Errors);
    }

    [Fact]
    public async Task GetRevenue_ValidRange_ReturnsPaymentAggregationAndEmptyDay()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Accountant);
        await SeedPaymentsAsync(factory);

        var response = await client.GetAsync(
            "/api/reports/revenue?fromDate=2026-07-30&toDate=2026-08-01");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<RevenueReportResponse>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.NotNull(body.Data);
        Assert.Equal(60m, body.Data.TotalRevenue);
        Assert.Equal(3, body.Data.PaymentCount);
        Assert.Equal(2, body.Data.PaidSalesOrderCount);
        Assert.Collection(
            body.Data.DailyRevenue,
            item =>
            {
                Assert.Equal(new DateOnly(2026, 7, 30), item.Date);
                Assert.Equal(30m, item.Revenue);
                Assert.Equal(2, item.PaymentCount);
            },
            item =>
            {
                Assert.Equal(new DateOnly(2026, 7, 31), item.Date);
                Assert.Equal(0, item.Revenue);
                Assert.Equal(0, item.PaymentCount);
            },
            item =>
            {
                Assert.Equal(new DateOnly(2026, 8, 1), item.Date);
                Assert.Equal(30m, item.Revenue);
                Assert.Equal(1, item.PaymentCount);
            });
    }

    private static async Task SeedPaymentsAsync(MiniErpApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var firstOrder = AddOrder(dbContext, "SO-API-REPORT-001");
        var secondOrder = AddOrder(dbContext, "SO-API-REPORT-002");
        AddPayment(dbContext, firstOrder, 10m, new DateTimeOffset(2026, 7, 30, 0, 0, 0, TimeSpan.Zero));
        AddPayment(dbContext, firstOrder, 20m, new DateTimeOffset(2026, 7, 30, 23, 59, 59, TimeSpan.Zero));
        AddPayment(dbContext, secondOrder, 30m, new DateTimeOffset(2026, 8, 1, 12, 0, 0, TimeSpan.Zero));
        AddPayment(dbContext, secondOrder, 40m, new DateTimeOffset(2026, 8, 2, 0, 0, 0, TimeSpan.Zero));
        await dbContext.SaveChangesAsync();
    }

    private static SalesOrder AddOrder(AppDbContext dbContext, string orderNumber)
    {
        var now = DateTimeOffset.UtcNow;
        var order = new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = orderNumber,
            Customer = new Customer
            {
                Id = Guid.NewGuid(),
                Name = $"Customer {orderNumber}",
                IsActive = true,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            },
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
