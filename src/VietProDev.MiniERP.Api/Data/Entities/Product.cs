namespace VietProDev.MiniERP.Api.Data.Entities;

public sealed class Product
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Sku { get; set; } = string.Empty;

    public string? Description { get; set; }

    public decimal CostPrice { get; set; }

    public decimal SellingPrice { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public Guid CategoryId { get; set; }

    public Category Category { get; set; } = null!;

    public Guid UnitId { get; set; }

    public Unit Unit { get; set; } = null!;

    public Inventory? Inventory { get; set; }

    public ICollection<StockTransaction> StockTransactions { get; set; } = [];

    public ICollection<PurchaseOrderItem> PurchaseOrderItems { get; set; } = [];

    public ICollection<SalesOrderItem> SalesOrderItems { get; set; } = [];
}
