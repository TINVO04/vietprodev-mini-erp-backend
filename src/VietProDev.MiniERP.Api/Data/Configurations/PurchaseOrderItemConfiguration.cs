using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class PurchaseOrderItemConfiguration : IEntityTypeConfiguration<PurchaseOrderItem>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderItem> builder)
    {
        builder.ToTable(
            "purchase_order_items",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_purchase_order_items_quantity_positive",
                    "\"quantity\" > 0");
                table.HasCheckConstraint(
                    "ck_purchase_order_items_unit_price_non_negative",
                    "\"unit_price\" >= 0");
                table.HasCheckConstraint(
                    "ck_purchase_order_items_line_total_non_negative",
                    "\"line_total\" >= 0");
            });

        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id)
            .HasColumnName("id");

        builder.Property(item => item.PurchaseOrderId)
            .HasColumnName("purchase_order_id");

        builder.Property(item => item.ProductId)
            .HasColumnName("product_id");

        builder.Property(item => item.Quantity)
            .HasColumnName("quantity")
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(item => item.UnitPrice)
            .HasColumnName("unit_price")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(item => item.LineTotal)
            .HasColumnName("line_total")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.HasOne(item => item.PurchaseOrder)
            .WithMany(order => order.Items)
            .HasForeignKey(item => item.PurchaseOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(item => item.Product)
            .WithMany(product => product.PurchaseOrderItems)
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(item => item.PurchaseOrderId)
            .HasDatabaseName("ix_purchase_order_items_purchase_order_id");

        builder.HasIndex(item => item.ProductId)
            .HasDatabaseName("ix_purchase_order_items_product_id");
    }
}
