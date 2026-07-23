namespace VietProDev.MiniERP.Api.Data.Entities;

public sealed class Payment
{
    public Guid Id { get; set; }

    public Guid SalesOrderId { get; set; }

    public SalesOrder SalesOrder { get; set; } = null!;

    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; }

    public string? ReferenceNumber { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset PaidAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}
