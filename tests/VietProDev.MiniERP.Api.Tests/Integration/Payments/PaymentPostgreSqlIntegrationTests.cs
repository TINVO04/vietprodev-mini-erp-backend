using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Payments;
using VietProDev.MiniERP.Api.Features.Payments.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Payments;

public sealed class PaymentPostgreSqlIntegrationTests
{
    private const string ConnectionStringEnvironmentVariable =
        "InventoryIntegrationTests__ConnectionString";

    [PostgreSqlFact]
    public async Task CreateAsync_ValidPayment_PersistsPaymentAndStatusAtomically()
    {
        var fixture = await SeedConfirmedOrderAsync(totalAmount: 100m);

        try
        {
            await using (var paymentDbContext = CreateDbContext())
            {
                var service = new PaymentService(
                    paymentDbContext,
                    NullLogger<PaymentService>.Instance);

                var response = await service.CreateAsync(
                    fixture.SalesOrderId,
                    new CreatePaymentRequest(
                        40m,
                        PaymentMethod.BankTransfer,
                        " PG-PAY-001 ",
                        " PostgreSQL atomic payment "));

                Assert.Equal(fixture.SalesOrderId, response.SalesOrderId);
                Assert.Equal(40m, response.Amount);
                Assert.Equal(PaymentMethod.BankTransfer, response.Method);
                Assert.Equal("PG-PAY-001", response.ReferenceNumber);
                Assert.Equal("PostgreSQL atomic payment", response.Note);
            }

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.SalesOrderId);
            var payment = await verificationDbContext.Payments
                .AsNoTracking()
                .SingleAsync(existingPayment =>
                    existingPayment.SalesOrderId == fixture.SalesOrderId);

            Assert.Equal(PaymentStatus.Partial, order.PaymentStatus);
            Assert.Equal(40m, payment.Amount);
            Assert.Equal(PaymentMethod.BankTransfer, payment.Method);
            Assert.Equal("PG-PAY-001", payment.ReferenceNumber);
            Assert.Equal("PostgreSQL atomic payment", payment.Note);
        }
        finally
        {
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task CreateAsync_InjectedPostSaveFailure_RollsBackPaymentAndStatus()
    {
        var fixture = await SeedConfirmedOrderAsync(totalAmount: 100m);

        try
        {
            await using (var paymentDbContext = CreateDbContext(
                new PaymentPostSaveFailureInterceptor()))
            {
                var service = new PaymentService(
                    paymentDbContext,
                    NullLogger<PaymentService>.Instance);

                var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    service.CreateAsync(
                        fixture.SalesOrderId,
                        new CreatePaymentRequest(
                            100m,
                            PaymentMethod.Cash,
                            "PG-ROLLBACK-001",
                            "Must be rolled back")));

                Assert.Equal("Injected payment post-save failure.", exception.Message);
            }

            await using var verificationDbContext = CreateDbContext();
            var order = await verificationDbContext.SalesOrders
                .AsNoTracking()
                .SingleAsync(existingOrder =>
                    existingOrder.Id == fixture.SalesOrderId);
            var payments = await verificationDbContext.Payments
                .AsNoTracking()
                .Where(existingPayment =>
                    existingPayment.SalesOrderId == fixture.SalesOrderId)
                .ToListAsync();

            Assert.Equal(PaymentStatus.Unpaid, order.PaymentStatus);
            Assert.Empty(payments);
        }
        finally
        {
            await CleanupAsync(fixture);
        }
    }

    private static AppDbContext CreateDbContext(IInterceptor? interceptor = null)
    {
        var connectionString = Environment.GetEnvironmentVariable(
            ConnectionStringEnvironmentVariable)
            ?? throw new InvalidOperationException(
                $"Environment variable '{ConnectionStringEnvironmentVariable}' is not configured.");
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString);

        if (interceptor is not null)
        {
            optionsBuilder.AddInterceptors(interceptor);
        }

        return new AppDbContext(optionsBuilder.Options);
    }

    private static async Task<PaymentFixture> SeedConfirmedOrderAsync(decimal totalAmount)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();

        var suffix = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Name = $"Payment integration customer {suffix}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var order = new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"SO-PAY-IT-{suffix}",
            CustomerId = customer.Id,
            Status = SalesOrderStatus.Confirmed,
            PaymentStatus = PaymentStatus.Unpaid,
            TotalAmount = totalAmount,
            OrderedAtUtc = now,
            ConfirmedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Customers.Add(customer);
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();

        return new PaymentFixture(order.Id, customer.Id);
    }

    private static async Task CleanupAsync(PaymentFixture fixture)
    {
        await using var dbContext = CreateDbContext();

        var payments = await dbContext.Payments
            .Where(payment => payment.SalesOrderId == fixture.SalesOrderId)
            .ToListAsync();
        var order = await dbContext.SalesOrders
            .SingleOrDefaultAsync(existingOrder =>
                existingOrder.Id == fixture.SalesOrderId);
        var customer = await dbContext.Customers
            .SingleOrDefaultAsync(existingCustomer =>
                existingCustomer.Id == fixture.CustomerId);

        dbContext.Payments.RemoveRange(payments);
        if (order is not null)
        {
            dbContext.SalesOrders.Remove(order);
        }

        if (customer is not null)
        {
            dbContext.Customers.Remove(customer);
        }

        await dbContext.SaveChangesAsync();
    }

    private sealed record PaymentFixture(Guid SalesOrderId, Guid CustomerId);

    private sealed class PaymentPostSaveFailureInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<Payment>()
                .Any(entry => entry.State == EntityState.Unchanged) == true)
            {
                throw new InvalidOperationException(
                    "Injected payment post-save failure.");
            }

            return base.SavedChangesAsync(
                eventData,
                result,
                cancellationToken);
        }
    }

    private sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(
                    ConnectionStringEnvironmentVariable)))
            {
                Skip =
                    $"Set '{ConnectionStringEnvironmentVariable}' to run PostgreSQL integration tests.";
            }
        }
    }
}
