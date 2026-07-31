using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Features.Jobs.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Jobs;

public sealed class DailySummaryJobApiTests
{
    [Fact]
    public async Task RunDailySummary_WithoutToken_ReturnsUnifiedUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/jobs/daily-summary/run", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Equal(
            "Authentication is required or the access token is invalid.",
            body.Message);
    }

    [Theory]
    [InlineData(SystemRoles.Manager)]
    [InlineData(SystemRoles.Staff)]
    [InlineData(SystemRoles.Accountant)]
    public async Task RunDailySummary_NonAdminRole_ReturnsUnifiedForbidden(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.PostAsync("/api/jobs/daily-summary/run", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Equal("You do not have permission to access this resource.", body.Message);
    }

    [Fact]
    public async Task RunDailySummary_AdminRole_ReturnsPreviousUtcDaySummary()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var expectedDate = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime.AddDays(-1));

        var response = await client.PostAsync("/api/jobs/daily-summary/run", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<DailySummaryResponse>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.NotNull(body.Data);
        Assert.Equal(expectedDate, body.Data.SummaryDate);
        Assert.Equal("Daily summary job completed successfully.", body.Message);
    }

    [Fact]
    public async Task RunDailySummary_RepeatedAdminRun_UpdatesSameSummaryWithoutDuplicate()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var firstResponse = await client.PostAsync("/api/jobs/daily-summary/run", null);
        var firstBody = await firstResponse.Content.ReadFromJsonAsync<
            ApiResponse<DailySummaryResponse>>();
        var secondResponse = await client.PostAsync("/api/jobs/daily-summary/run", null);
        var secondBody = await secondResponse.Content.ReadFromJsonAsync<
            ApiResponse<DailySummaryResponse>>();

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        Assert.NotNull(firstBody?.Data);
        Assert.NotNull(secondBody?.Data);
        Assert.Equal(firstBody.Data.Id, secondBody.Data.Id);
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await dbContext.DailySummaries.CountAsync());
    }
}
