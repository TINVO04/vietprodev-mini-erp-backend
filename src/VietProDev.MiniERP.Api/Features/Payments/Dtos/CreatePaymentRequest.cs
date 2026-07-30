using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Features.Payments.Dtos;

public sealed record CreatePaymentRequest(
    decimal Amount,
    PaymentMethod Method,
    string? ReferenceNumber,
    string? Note);
