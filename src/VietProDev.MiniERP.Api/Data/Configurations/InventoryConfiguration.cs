using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class InventoryConfiguration : IEntityTypeConfiguration<Inventory>
{
    public void Configure(EntityTypeBuilder<Inventory> builder)
    {
        builder.ToTable(
            "inventory",
            table => table.HasCheckConstraint(
                "ck_inventory_quantity_non_negative",
                "\"quantity\" >= 0"));

        builder.HasKey(inventory => inventory.Id);

        builder.Property(inventory => inventory.Id)
            .HasColumnName("id");

        builder.Property(inventory => inventory.ProductId)
            .HasColumnName("product_id");

        builder.Property(inventory => inventory.Quantity)
            .HasColumnName("quantity")
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(inventory => inventory.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .IsRequired();

        builder.HasOne(inventory => inventory.Product)
            .WithOne(product => product.Inventory)
            .HasForeignKey<Inventory>(inventory => inventory.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(inventory => inventory.ProductId)
            .IsUnique()
            .HasDatabaseName("ux_inventory_product_id");
    }
}
