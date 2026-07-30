using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

public sealed record SalesOrderResponse(
    Guid Id,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    SalesOrderStatus Status,
    PaymentStatus PaymentStatus,
    decimal TotalAmount,
    DateTimeOffset OrderedAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<SalesOrderItemResponse> Items);
