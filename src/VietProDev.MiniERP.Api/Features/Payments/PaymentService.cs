using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Payments.Dtos;

namespace VietProDev.MiniERP.Api.Features.Payments;

public sealed class PaymentService(
    AppDbContext dbContext,
    ILogger<PaymentService> logger) : IPaymentService
{
    public async Task<PaymentResponse> CreateAsync(
        Guid salesOrderId,
        CreatePaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);

        try
        {
            await LockSalesOrderAsync(salesOrderId, cancellationToken);
            var order = await dbContext.SalesOrders
                .SingleOrDefaultAsync(
                    salesOrder => salesOrder.Id == salesOrderId,
                    cancellationToken)
                ?? throw new NotFoundException($"Sales order '{salesOrderId}' was not found.");

            EnsureOrderCanReceivePayment(order);

            var paidAmount = await dbContext.Payments
                .Where(payment => payment.SalesOrderId == salesOrderId)
                .SumAsync(payment => payment.Amount, cancellationToken);
            var updatedPaidAmount = AddPaymentAmount(paidAmount, request.Amount);
            if (updatedPaidAmount > order.TotalAmount)
            {
                throw new ConflictException(
                    $"Payment amount exceeds the remaining balance for sales order '{salesOrderId}'.");
            }

            var now = DateTimeOffset.UtcNow;
            var payment = new Payment
            {
                Id = Guid.NewGuid(),
                SalesOrderId = salesOrderId,
                Amount = request.Amount,
                Method = request.Method,
                ReferenceNumber = NormalizeOptionalText(request.ReferenceNumber),
                Note = NormalizeOptionalText(request.Note),
                PaidAtUtc = now,
                CreatedAtUtc = now
            };

            order.PaymentStatus = updatedPaidAmount == order.TotalAmount
                ? PaymentStatus.Paid
                : PaymentStatus.Partial;
            order.UpdatedAtUtc = now;
            dbContext.Payments.Add(payment);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            logger.LogInformation(
                "Payment {PaymentId} was created for sales order {SalesOrderId}.",
                payment.Id,
                salesOrderId);

            return MapToResponse(payment);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            throw;
        }
    }

    public async Task<IReadOnlyList<PaymentResponse>> GetAllAsync(
        Guid salesOrderId,
        CancellationToken cancellationToken = default)
    {
        var orderExists = await dbContext.SalesOrders
            .AsNoTracking()
            .AnyAsync(salesOrder => salesOrder.Id == salesOrderId, cancellationToken);
        if (!orderExists)
        {
            throw new NotFoundException($"Sales order '{salesOrderId}' was not found.");
        }

        return await dbContext.Payments
            .AsNoTracking()
            .Where(payment => payment.SalesOrderId == salesOrderId)
            .OrderBy(payment => payment.PaidAtUtc)
            .ThenBy(payment => payment.CreatedAtUtc)
            .ThenBy(payment => payment.Id)
            .Select(payment => new PaymentResponse(
                payment.Id,
                payment.SalesOrderId,
                payment.Amount,
                payment.Method,
                payment.ReferenceNumber,
                payment.Note,
                payment.PaidAtUtc,
                payment.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<PaymentResponse> GetByIdAsync(
        Guid salesOrderId,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var payment = await dbContext.Payments
            .AsNoTracking()
            .Where(payment =>
                payment.SalesOrderId == salesOrderId &&
                payment.Id == id)
            .Select(payment => new PaymentResponse(
                payment.Id,
                payment.SalesOrderId,
                payment.Amount,
                payment.Method,
                payment.ReferenceNumber,
                payment.Note,
                payment.PaidAtUtc,
                payment.CreatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);

        return payment
            ?? throw new NotFoundException(
                $"Payment '{id}' was not found for sales order '{salesOrderId}'.");
    }

    private static void EnsureOrderCanReceivePayment(SalesOrder order)
    {
        if (order.Status != SalesOrderStatus.Confirmed)
        {
            throw new ConflictException(
                $"Sales order '{order.Id}' cannot receive payments from status '{order.Status}'.");
        }

        if (order.PaymentStatus == PaymentStatus.Paid)
        {
            throw new ConflictException($"Sales order '{order.Id}' is already fully paid.");
        }
    }

    private static decimal AddPaymentAmount(decimal paidAmount, decimal paymentAmount)
    {
        try
        {
            return checked(paidAmount + paymentAmount);
        }
        catch (OverflowException)
        {
            throw new ConflictException("Payment total exceeds the supported amount.");
        }
    }

    private static string? NormalizeOptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        CancellationToken cancellationToken) =>
        dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

    private async Task LockSalesOrderAsync(
        Guid salesOrderId,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM sales_orders WHERE id = {salesOrderId} FOR UPDATE",
            cancellationToken);
    }

    private static PaymentResponse MapToResponse(Payment payment) =>
        new(
            payment.Id,
            payment.SalesOrderId,
            payment.Amount,
            payment.Method,
            payment.ReferenceNumber,
            payment.Note,
            payment.PaidAtUtc,
            payment.CreatedAtUtc);
}
