using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Features.Payments.Dtos;

public sealed record PaymentResponse(
    Guid Id,
    Guid SalesOrderId,
    decimal Amount,
    PaymentMethod Method,
    string? ReferenceNumber,
    string? Note,
    DateTimeOffset PaidAtUtc,
    DateTimeOffset CreatedAtUtc);
