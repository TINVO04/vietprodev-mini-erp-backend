using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Tests.Integration;

internal sealed class MiniErpApiFactory : WebApplicationFactory<Program>
{
    private readonly string databaseName = $"mini-erp-integration-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting(
            "ConnectionStrings:DefaultConnection",
            "Host=localhost;Database=integration-tests;Username=test;Password=test");
        builder.UseSetting("Jwt:Issuer", "VietProDev.MiniERP.Tests");
        builder.UseSetting("Jwt:Audience", "VietProDev.MiniERP.Tests.Client");
        builder.UseSetting(
            "Jwt:SigningKey",
            "integration-test-signing-key-with-at-least-32-bytes");
        builder.UseSetting("Jwt:ExpirationMinutes", "60");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(databaseName));
        });
    }

    public async Task AddSalesOrderAsync(Guid customerId)
    {
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;

        dbContext.SalesOrders.Add(new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"SO-TEST-{Guid.NewGuid():N}",
            CustomerId = customerId,
            Status = SalesOrderStatus.Draft,
            PaymentStatus = PaymentStatus.Unpaid,
            TotalAmount = 0,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });

        await dbContext.SaveChangesAsync();
    }

    public async Task AddPurchaseOrderAsync(Guid supplierId)
    {
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;

        dbContext.PurchaseOrders.Add(new PurchaseOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"PO-TEST-{Guid.NewGuid():N}",
            SupplierId = supplierId,
            Status = PurchaseOrderStatus.Draft,
            TotalAmount = 0,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });

        await dbContext.SaveChangesAsync();
    }

    public async Task DeactivateUserAsync(Guid userId)
    {
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await dbContext.Users.SingleAsync(candidate => candidate.Id == userId);

        user.IsActive = false;
        user.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync();
    }
}
