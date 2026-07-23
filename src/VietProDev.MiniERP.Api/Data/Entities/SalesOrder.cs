namespace VietProDev.MiniERP.Api.Data.Entities;

public sealed class SalesOrder
{
    public Guid Id { get; set; }

    public string OrderNumber { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public Customer Customer { get; set; } = null!;

    public SalesOrderStatus Status { get; set; } = SalesOrderStatus.Draft;

    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;

    public decimal TotalAmount { get; set; }

    public DateTimeOffset OrderedAtUtc { get; set; }

    public DateTimeOffset? ConfirmedAtUtc { get; set; }

    public DateTimeOffset? CancelledAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public ICollection<SalesOrderItem> Items { get; set; } = [];

    public ICollection<Payment> Payments { get; set; } = [];
}
