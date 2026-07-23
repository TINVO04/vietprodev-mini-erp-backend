namespace VietProDev.MiniERP.Api.Data.Entities;

public sealed class SalesOrderItem
{
    public Guid Id { get; set; }

    public Guid SalesOrderId { get; set; }

    public SalesOrder SalesOrder { get; set; } = null!;

    public Guid ProductId { get; set; }

    public Product Product { get; set; } = null!;

    public decimal Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal LineTotal { get; set; }
}
