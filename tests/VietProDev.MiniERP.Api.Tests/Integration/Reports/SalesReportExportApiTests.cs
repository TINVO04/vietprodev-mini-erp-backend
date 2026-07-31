using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Reports;

namespace VietProDev.MiniERP.Api.Tests.Integration.Reports;

public sealed class SalesReportExportApiTests
{
    [Fact]
    public async Task ExportSales_WithoutToken_ReturnsUnifiedUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/reports/sales/export");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Equal(
            "Authentication is required or the access token is invalid.",
            body.Message);
    }

    [Fact]
    public async Task ExportSales_StaffRole_ReturnsUnifiedForbidden()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Staff);

        var response = await client.GetAsync("/api/reports/sales/export");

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
    public async Task ExportSales_AllowedRole_ReturnsCsvFile(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.GetAsync("/api/reports/sales/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"');
        Assert.NotNull(fileName);
        Assert.StartsWith("sales-report-", fileName, StringComparison.Ordinal);
        Assert.EndsWith(".csv", fileName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportSales_WithOrders_ReturnsBomHeaderAndEscapedContent()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Accountant);
        await SeedSalesOrderAsync(factory);

        var response = await client.GetAsync("/api/reports/sales/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadAsByteArrayAsync();
        Assert.True(content.Length >= 3);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, content[..3]);
        var csv = Encoding.UTF8.GetString(content, 3, content.Length - 3);
        Assert.StartsWith(
            "OrderNumber,CustomerName,Status,PaymentStatus,TotalAmount," +
            "OrderedAtUtc,ConfirmedAtUtc,CancelledAtUtc\r\n",
            csv,
            StringComparison.Ordinal);
        Assert.Contains(
            "SO-API-EXPORT,\"Customer, \"\"CSV\"\"\",Confirmed,Partial,125.50,",
            csv,
            StringComparison.Ordinal);
    }

    private static async Task SeedSalesOrderAsync(MiniErpApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orderedAtUtc = new DateTimeOffset(2026, 7, 31, 1, 2, 3, TimeSpan.Zero);
        dbContext.SalesOrders.Add(new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = "SO-API-EXPORT",
            Customer = new Customer
            {
                Id = Guid.NewGuid(),
                Name = "Customer, \"CSV\"",
                IsActive = true,
                CreatedAtUtc = orderedAtUtc,
                UpdatedAtUtc = orderedAtUtc
            },
            Status = SalesOrderStatus.Confirmed,
            PaymentStatus = PaymentStatus.Partial,
            TotalAmount = 125.50m,
            OrderedAtUtc = orderedAtUtc,
            ConfirmedAtUtc = orderedAtUtc.AddMinutes(1),
            CreatedAtUtc = orderedAtUtc,
            UpdatedAtUtc = orderedAtUtc
        });
        await dbContext.SaveChangesAsync();
    }
}
