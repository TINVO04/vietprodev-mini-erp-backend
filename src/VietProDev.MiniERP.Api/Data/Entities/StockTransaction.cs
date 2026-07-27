namespace VietProDev.MiniERP.Api.Data.Entities;

public sealed class StockTransaction
{
    public Guid Id { get; set; }

    public Guid ProductId { get; set; }

    public Product Product { get; set; } = null!;

    public StockTransactionType Type { get; set; }

    public decimal Quantity { get; set; }

    public string Reason { get; set; } = string.Empty;

    public string? ReferenceType { get; set; }

    public Guid? ReferenceId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}
