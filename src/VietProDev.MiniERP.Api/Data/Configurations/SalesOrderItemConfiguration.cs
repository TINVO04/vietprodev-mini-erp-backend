using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class SalesOrderItemConfiguration : IEntityTypeConfiguration<SalesOrderItem>
{
    public void Configure(EntityTypeBuilder<SalesOrderItem> builder)
    {
        builder.ToTable(
            "sales_order_items",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_sales_order_items_quantity_positive",
                    "\"quantity\" > 0");
                table.HasCheckConstraint(
                    "ck_sales_order_items_unit_price_non_negative",
                    "\"unit_price\" >= 0");
                table.HasCheckConstraint(
                    "ck_sales_order_items_line_total_non_negative",
                    "\"line_total\" >= 0");
            });

        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id)
            .HasColumnName("id");

        builder.Property(item => item.SalesOrderId)
            .HasColumnName("sales_order_id");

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

        builder.HasOne(item => item.SalesOrder)
            .WithMany(order => order.Items)
            .HasForeignKey(item => item.SalesOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(item => item.Product)
            .WithMany(product => product.SalesOrderItems)
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(item => item.SalesOrderId)
            .HasDatabaseName("ix_sales_order_items_sales_order_id");

        builder.HasIndex(item => item.ProductId)
            .HasDatabaseName("ix_sales_order_items_product_id");
    }
}
