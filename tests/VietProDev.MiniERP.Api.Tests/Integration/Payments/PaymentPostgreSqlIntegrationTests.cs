using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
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

    [PostgreSqlFact]
    public async Task CreateAsync_ConcurrentPaymentsExceedTotal_OnlyOnePartialPaymentCommits()
    {
        var fixture = await SeedConfirmedOrderAsync(totalAmount: 100m);
        var lockBarrier = new PaymentLockBarrierInterceptor(participantCount: 2);
        using var timeoutCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            await using var firstDbContext = CreateDbContext(lockBarrier);
            await using var secondDbContext = CreateDbContext(lockBarrier);
            var firstService = new PaymentService(
                firstDbContext,
                NullLogger<PaymentService>.Instance);
            var secondService = new PaymentService(
                secondDbContext,
                NullLogger<PaymentService>.Instance);
            var startSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var firstPaymentTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await firstService.CreateAsync(
                    fixture.SalesOrderId,
                    new CreatePaymentRequest(
                        60m,
                        PaymentMethod.Cash,
                        "PG-CONCURRENT-PARTIAL-1",
                        null),
                    timeoutCancellation.Token);
            });
            var secondPaymentTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await secondService.CreateAsync(
                    fixture.SalesOrderId,
                    new CreatePaymentRequest(
                        60m,
                        PaymentMethod.BankTransfer,
                        "PG-CONCURRENT-PARTIAL-2",
                        null),
                    timeoutCancellation.Token);
            });

            startSignal.SetResult();
            var results = await Task.WhenAll(firstPaymentTask, secondPaymentTask);

            Assert.Single(results, exception => exception is null);
            Assert.Single(results, exception => exception is ConflictException);
            Assert.Equal(2, lockBarrier.LockCommandCount);

            await AssertPersistedPaymentStateAsync(
                fixture.SalesOrderId,
                PaymentStatus.Partial,
                expectedPaidAmount: 60m,
                expectedPaymentCount: 1,
                timeoutCancellation.Token);
        }
        finally
        {
            lockBarrier.Release();
            await CleanupAsync(fixture);
        }
    }

    [PostgreSqlFact]
    public async Task CreateAsync_ConcurrentFinalPayments_OnlyOneCompletesOrder()
    {
        var fixture = await SeedConfirmedOrderAsync(
            totalAmount: 100m,
            existingPaidAmount: 60m);
        var lockBarrier = new PaymentLockBarrierInterceptor(participantCount: 2);
        using var timeoutCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            await using var firstDbContext = CreateDbContext(lockBarrier);
            await using var secondDbContext = CreateDbContext(lockBarrier);
            var firstService = new PaymentService(
                firstDbContext,
                NullLogger<PaymentService>.Instance);
            var secondService = new PaymentService(
                secondDbContext,
                NullLogger<PaymentService>.Instance);
            var startSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var firstPaymentTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await firstService.CreateAsync(
                    fixture.SalesOrderId,
                    new CreatePaymentRequest(
                        40m,
                        PaymentMethod.Cash,
                        "PG-CONCURRENT-FINAL-1",
                        null),
                    timeoutCancellation.Token);
            });
            var secondPaymentTask = CaptureExceptionAsync(async () =>
            {
                await startSignal.Task.WaitAsync(timeoutCancellation.Token);
                await secondService.CreateAsync(
                    fixture.SalesOrderId,
                    new CreatePaymentRequest(
                        40m,
                        PaymentMethod.BankTransfer,
                        "PG-CONCURRENT-FINAL-2",
                        null),
                    timeoutCancellation.Token);
            });

            startSignal.SetResult();
            var results = await Task.WhenAll(firstPaymentTask, secondPaymentTask);

            Assert.Single(results, exception => exception is null);
            Assert.Single(results, exception => exception is ConflictException);
            Assert.Equal(2, lockBarrier.LockCommandCount);

            await AssertPersistedPaymentStateAsync(
                fixture.SalesOrderId,
                PaymentStatus.Paid,
                expectedPaidAmount: 100m,
                expectedPaymentCount: 2,
                timeoutCancellation.Token);
        }
        finally
        {
            lockBarrier.Release();
            await CleanupAsync(fixture);
        }
    }

    private static async Task<Exception?> CaptureExceptionAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static async Task AssertPersistedPaymentStateAsync(
        Guid salesOrderId,
        PaymentStatus expectedStatus,
        decimal expectedPaidAmount,
        int expectedPaymentCount,
        CancellationToken cancellationToken)
    {
        await using var verificationDbContext = CreateDbContext();
        var order = await verificationDbContext.SalesOrders
            .AsNoTracking()
            .SingleAsync(
                existingOrder => existingOrder.Id == salesOrderId,
                cancellationToken);
        var payments = await verificationDbContext.Payments
            .AsNoTracking()
            .Where(payment => payment.SalesOrderId == salesOrderId)
            .ToListAsync(cancellationToken);

        Assert.Equal(expectedStatus, order.PaymentStatus);
        Assert.Equal(expectedPaymentCount, payments.Count);
        Assert.Equal(expectedPaidAmount, payments.Sum(payment => payment.Amount));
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

    private static async Task<PaymentFixture> SeedConfirmedOrderAsync(
        decimal totalAmount,
        decimal existingPaidAmount = 0m)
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
            PaymentStatus = existingPaidAmount > 0m
                ? PaymentStatus.Partial
                : PaymentStatus.Unpaid,
            TotalAmount = totalAmount,
            OrderedAtUtc = now,
            ConfirmedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Customers.Add(customer);
        dbContext.SalesOrders.Add(order);
        if (existingPaidAmount > 0m)
        {
            dbContext.Payments.Add(new Payment
            {
                Id = Guid.NewGuid(),
                SalesOrderId = order.Id,
                Amount = existingPaidAmount,
                Method = PaymentMethod.Other,
                ReferenceNumber = $"PG-EXISTING-{suffix}",
                Note = "Existing payment for concurrency test",
                PaidAtUtc = now,
                CreatedAtUtc = now
            });
        }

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

    private sealed class PaymentLockBarrierInterceptor(int participantCount) :
        DbCommandInterceptor
    {
        private readonly TaskCompletionSource releaseSignal = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private int arrivedParticipantCount;
        private int lockCommandCount;

        public int LockCommandCount => Volatile.Read(ref lockCommandCount);

        public void Release() => releaseSignal.TrySetResult();

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (IsPaymentSalesOrderLockCommand(command.CommandText))
            {
                Interlocked.Increment(ref lockCommandCount);
                if (Interlocked.Increment(ref arrivedParticipantCount) == participantCount)
                {
                    releaseSignal.TrySetResult();
                }

                await releaseSignal.Task.WaitAsync(cancellationToken);
            }

            return await base.NonQueryExecutingAsync(
                command,
                eventData,
                result,
                cancellationToken);
        }
    }

    private static bool IsPaymentSalesOrderLockCommand(string commandText) =>
        commandText.Contains(
            "SELECT id FROM sales_orders",
            StringComparison.OrdinalIgnoreCase) &&
        commandText.Contains("FOR UPDATE", StringComparison.OrdinalIgnoreCase);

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
