namespace VietProDev.MiniERP.Api.Data.Entities;

public sealed class Inventory
{
    public Guid Id { get; set; }

    public Guid ProductId { get; set; }

    public Product Product { get; set; } = null!;

    public decimal Quantity { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}
