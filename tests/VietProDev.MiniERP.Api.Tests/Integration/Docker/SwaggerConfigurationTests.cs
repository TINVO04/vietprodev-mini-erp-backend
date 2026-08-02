using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VietProDev.MiniERP.Api.Data;

namespace VietProDev.MiniERP.Api.Tests.Integration.Docker;

public sealed class SwaggerConfigurationTests
{
    [Fact]
    public async Task Production_WhenSwaggerIsEnabled_ReturnsOpenApiDocument()
    {
        await using var factory = new SwaggerApiFactory(swaggerEnabled: true);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/json",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "\"openapi\"",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Production_WhenSwaggerIsDisabled_ReturnsNotFound()
    {
        await using var factory = new SwaggerApiFactory(swaggerEnabled: false);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed class SwaggerApiFactory(bool swaggerEnabled) : WebApplicationFactory<Program>
    {
        private readonly string databaseName = $"swagger-configuration-{Guid.NewGuid()}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting(
                "ConnectionStrings:DefaultConnection",
                "Host=localhost;Database=swagger-tests;Username=test;Password=test");
            builder.UseSetting("Jwt:Issuer", "VietProDev.MiniERP.Swagger.Tests");
            builder.UseSetting("Jwt:Audience", "VietProDev.MiniERP.Swagger.Tests.Client");
            builder.UseSetting(
                "Jwt:SigningKey",
                "swagger-integration-test-signing-key-at-least-32-bytes");
            builder.UseSetting("Jwt:ExpirationMinutes", "60");
            builder.UseSetting("Swagger:Enabled", swaggerEnabled.ToString());
            builder.UseSetting("Jobs:DailySummary:Enabled", "false");

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.AddDbContext<AppDbContext>(options =>
                    options.UseInMemoryDatabase(databaseName));
            });
        }
    }
}
