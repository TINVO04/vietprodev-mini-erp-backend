using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Payments;
using VietProDev.MiniERP.Api.Features.Payments.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class PaymentServiceTests
{
    [Fact]
    public async Task CreateAsync_MissingSalesOrder_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(
            () => service.CreateAsync(Guid.NewGuid(), CreateRequest(25)));

        Assert.Contains("was not found", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await dbContext.Payments.ToListAsync());
    }

    [Theory]
    [InlineData(SalesOrderStatus.Draft)]
    [InlineData(SalesOrderStatus.Cancelled)]
    public async Task CreateAsync_NonConfirmedSalesOrder_ThrowsConflictException(
        SalesOrderStatus status)
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(dbContext, status: status);
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => service.CreateAsync(order.Id, CreateRequest(25)));

        Assert.Contains("cannot receive payments", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await dbContext.Payments.ToListAsync());
        Assert.Equal(PaymentStatus.Unpaid, order.PaymentStatus);
    }

    [Fact]
    public async Task CreateAsync_FirstPartialPayment_CreatesPaymentAndSetsPartialStatus()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(dbContext, totalAmount: 100);
        var service = CreateService(dbContext);

        var result = await service.CreateAsync(
            order.Id,
            CreateRequest(
                40,
                PaymentMethod.BankTransfer,
                "  REF-001  ",
                "  First installment  "));

        Assert.Equal(order.Id, result.SalesOrderId);
        Assert.Equal(40, result.Amount);
        Assert.Equal(PaymentMethod.BankTransfer, result.Method);
        Assert.Equal("REF-001", result.ReferenceNumber);
        Assert.Equal("First installment", result.Note);
        Assert.Equal(PaymentStatus.Partial, order.PaymentStatus);
        Assert.True(order.UpdatedAtUtc >= order.CreatedAtUtc);

        var persistedPayment = await dbContext.Payments.SingleAsync();
        Assert.Equal(result.Id, persistedPayment.Id);
        Assert.Equal(result.PaidAtUtc, persistedPayment.PaidAtUtc);
        Assert.Equal(result.CreatedAtUtc, persistedPayment.CreatedAtUtc);
    }

    [Fact]
    public async Task CreateAsync_ExactPayment_CreatesPaymentAndSetsPaidStatus()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(dbContext, totalAmount: 100);
        var service = CreateService(dbContext);

        await service.CreateAsync(order.Id, CreateRequest(100));

        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Equal(100, await dbContext.Payments.SumAsync(payment => payment.Amount));
    }

    [Fact]
    public async Task CreateAsync_PartialToPartial_CreatesPaymentAndKeepsPartialStatus()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(
            dbContext,
            totalAmount: 100,
            paymentStatus: PaymentStatus.Partial);
        await SeedPaymentAsync(dbContext, order.Id, 30);
        var service = CreateService(dbContext);

        await service.CreateAsync(order.Id, CreateRequest(20));

        Assert.Equal(PaymentStatus.Partial, order.PaymentStatus);
        Assert.Equal(50, await dbContext.Payments.SumAsync(payment => payment.Amount));
        Assert.Equal(2, await dbContext.Payments.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_PartialToPaid_CreatesFinalPaymentAndSetsPaidStatus()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(
            dbContext,
            totalAmount: 100,
            paymentStatus: PaymentStatus.Partial);
        await SeedPaymentAsync(dbContext, order.Id, 30);
        var service = CreateService(dbContext);

        await service.CreateAsync(order.Id, CreateRequest(70));

        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Equal(100, await dbContext.Payments.SumAsync(payment => payment.Amount));
        Assert.Equal(2, await dbContext.Payments.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_Overpayment_ThrowsConflictAndDoesNotChangeData()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(
            dbContext,
            totalAmount: 100,
            paymentStatus: PaymentStatus.Partial);
        var existingPayment = await SeedPaymentAsync(dbContext, order.Id, 80);
        var originalUpdatedAtUtc = order.UpdatedAtUtc;
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => service.CreateAsync(order.Id, CreateRequest(21)));

        Assert.Contains("remaining balance", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(PaymentStatus.Partial, order.PaymentStatus);
        Assert.Equal(originalUpdatedAtUtc, order.UpdatedAtUtc);
        Assert.Equal(existingPayment.Id, (await dbContext.Payments.SingleAsync()).Id);
    }

    [Fact]
    public async Task CreateAsync_FullyPaidOrder_ThrowsConflictAndDoesNotCreatePayment()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(
            dbContext,
            totalAmount: 100,
            paymentStatus: PaymentStatus.Paid);
        await SeedPaymentAsync(dbContext, order.Id, 100);
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => service.CreateAsync(order.Id, CreateRequest(1)));

        Assert.Contains("already fully paid", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Single(await dbContext.Payments.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_WhitespaceOptionalText_NormalizesToNull()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(dbContext);
        var service = CreateService(dbContext);

        var result = await service.CreateAsync(
            order.Id,
            CreateRequest(25, referenceNumber: "   ", note: "\t"));

        Assert.Null(result.ReferenceNumber);
        Assert.Null(result.Note);
        var payment = await dbContext.Payments.SingleAsync();
        Assert.Null(payment.ReferenceNumber);
        Assert.Null(payment.Note);
    }

    [Fact]
    public async Task GetAllAsync_MissingSalesOrder_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetAllAsync(Guid.NewGuid()));

        Assert.Contains("was not found", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetAllAsync_OrderWithoutPayments_ReturnsEmptyList()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(dbContext);
        var service = CreateService(dbContext);

        var result = await service.GetAllAsync(order.Id);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetAllAsync_PaymentsExist_ReturnsProjectedStableOrder()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(dbContext);
        var paidAtUtc = DateTimeOffset.UtcNow.AddMinutes(-2);
        var firstPayment = await SeedPaymentAsync(
            dbContext,
            order.Id,
            20,
            paidAtUtc,
            paidAtUtc,
            new Guid("00000000-0000-0000-0000-000000000001"),
            PaymentMethod.BankTransfer,
            "REF-FIRST",
            "First payment");
        var secondPayment = await SeedPaymentAsync(
            dbContext,
            order.Id,
            30,
            paidAtUtc,
            paidAtUtc,
            new Guid("00000000-0000-0000-0000-000000000002"),
            PaymentMethod.Other,
            "REF-SECOND",
            "Second payment");
        var laterPayment = await SeedPaymentAsync(
            dbContext,
            order.Id,
            50,
            paidAtUtc.AddMinutes(1),
            paidAtUtc.AddMinutes(1));
        var service = CreateService(dbContext);

        var result = await service.GetAllAsync(order.Id);

        Assert.Equal([firstPayment.Id, secondPayment.Id, laterPayment.Id], result.Select(item => item.Id));
        Assert.Equal(order.Id, result[0].SalesOrderId);
        Assert.Equal(20, result[0].Amount);
        Assert.Equal(PaymentMethod.BankTransfer, result[0].Method);
        Assert.Equal("REF-FIRST", result[0].ReferenceNumber);
        Assert.Equal("First payment", result[0].Note);
        Assert.Equal(firstPayment.PaidAtUtc, result[0].PaidAtUtc);
        Assert.Equal(firstPayment.CreatedAtUtc, result[0].CreatedAtUtc);
    }

    [Fact]
    public async Task GetByIdAsync_ExistingPayment_ReturnsMappedPayment()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(dbContext);
        var payment = await SeedPaymentAsync(
            dbContext,
            order.Id,
            25,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            method: PaymentMethod.BankTransfer,
            referenceNumber: "REF-001",
            note: "Customer payment");
        var service = CreateService(dbContext);

        var result = await service.GetByIdAsync(order.Id, payment.Id);

        Assert.Equal(payment.Id, result.Id);
        Assert.Equal(order.Id, result.SalesOrderId);
        Assert.Equal(payment.Amount, result.Amount);
        Assert.Equal(payment.Method, result.Method);
        Assert.Equal(payment.ReferenceNumber, result.ReferenceNumber);
        Assert.Equal(payment.Note, result.Note);
        Assert.Equal(payment.PaidAtUtc, result.PaidAtUtc);
        Assert.Equal(payment.CreatedAtUtc, result.CreatedAtUtc);
    }

    [Fact]
    public async Task GetByIdAsync_MissingPaymentOrWrongOrder_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var order = await SeedOrderAsync(dbContext);
        var payment = await SeedPaymentAsync(
            dbContext,
            order.Id,
            25,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByIdAsync(order.Id, Guid.NewGuid()));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByIdAsync(Guid.NewGuid(), payment.Id));
    }

    private static PaymentService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<PaymentService>.Instance);

    private static CreatePaymentRequest CreateRequest(
        decimal amount,
        PaymentMethod method = PaymentMethod.Cash,
        string? referenceNumber = "PAY-001",
        string? note = "Customer payment") =>
        new(amount, method, referenceNumber, note);

    private static async Task<SalesOrder> SeedOrderAsync(
        AppDbContext dbContext,
        decimal totalAmount = 100,
        SalesOrderStatus status = SalesOrderStatus.Confirmed,
        PaymentStatus paymentStatus = PaymentStatus.Unpaid)
    {
        var now = DateTimeOffset.UtcNow.AddMinutes(-1);
        var order = new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"SO-{Guid.NewGuid():N}",
            CustomerId = Guid.NewGuid(),
            Status = status,
            PaymentStatus = paymentStatus,
            TotalAmount = totalAmount,
            OrderedAtUtc = now,
            ConfirmedAtUtc = status == SalesOrderStatus.Confirmed ? now : null,
            CancelledAtUtc = status == SalesOrderStatus.Cancelled ? now : null,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        return order;
    }

    private static async Task<Payment> SeedPaymentAsync(
        AppDbContext dbContext,
        Guid salesOrderId,
        decimal amount,
        DateTimeOffset? paidAtUtc = null,
        DateTimeOffset? createdAtUtc = null,
        Guid? id = null,
        PaymentMethod method = PaymentMethod.Cash,
        string? referenceNumber = null,
        string? note = null)
    {
        var now = DateTimeOffset.UtcNow.AddSeconds(-1);
        var payment = new Payment
        {
            Id = id ?? Guid.NewGuid(),
            SalesOrderId = salesOrderId,
            Amount = amount,
            Method = method,
            ReferenceNumber = referenceNumber,
            Note = note,
            PaidAtUtc = paidAtUtc ?? now,
            CreatedAtUtc = createdAtUtc ?? now
        };

        dbContext.Payments.Add(payment);
        await dbContext.SaveChangesAsync();
        return payment;
    }
}
