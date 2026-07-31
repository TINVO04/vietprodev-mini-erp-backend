using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable(
            "purchase_orders",
            table => table.HasCheckConstraint(
                "ck_purchase_orders_total_amount_non_negative",
                "\"total_amount\" >= 0"));

        builder.HasKey(order => order.Id);

        builder.Property(order => order.Id)
            .HasColumnName("id");

        builder.Property(order => order.OrderNumber)
            .HasColumnName("order_number")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(order => order.SupplierId)
            .HasColumnName("supplier_id");

        builder.Property(order => order.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(order => order.TotalAmount)
            .HasColumnName("total_amount")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(order => order.OrderedAtUtc)
            .HasColumnName("ordered_at_utc")
            .IsRequired();

        builder.Property(order => order.ConfirmedAtUtc)
            .HasColumnName("confirmed_at_utc");

        builder.Property(order => order.CancelledAtUtc)
            .HasColumnName("cancelled_at_utc");

        builder.Property(order => order.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .IsRequired();

        builder.Property(order => order.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .IsRequired();

        builder.HasOne(order => order.Supplier)
            .WithMany(supplier => supplier.PurchaseOrders)
            .HasForeignKey(order => order.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(order => order.OrderNumber)
            .IsUnique()
            .HasDatabaseName("ux_purchase_orders_order_number");

        builder.HasIndex(order => order.SupplierId)
            .HasDatabaseName("ix_purchase_orders_supplier_id");

        builder.HasIndex(order => new
        {
            order.Status,
            order.OrderedAtUtc,
            order.Id
        })
            .IsDescending(false, true, true)
            .HasDatabaseName("ix_purchase_orders_status_ordered_at_utc_id");

        builder.HasIndex(order => new { order.OrderedAtUtc, order.Id })
            .IsDescending(true, true)
            .HasDatabaseName("ix_purchase_orders_ordered_at_utc_id");
    }
}
