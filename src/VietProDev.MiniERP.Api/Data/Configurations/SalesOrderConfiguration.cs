using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.ToTable(
            "sales_orders",
            table => table.HasCheckConstraint(
                "ck_sales_orders_total_amount_non_negative",
                "\"total_amount\" >= 0"));

        builder.HasKey(order => order.Id);

        builder.Property(order => order.Id)
            .HasColumnName("id");

        builder.Property(order => order.OrderNumber)
            .HasColumnName("order_number")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(order => order.CustomerId)
            .HasColumnName("customer_id");

        builder.Property(order => order.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(order => order.PaymentStatus)
            .HasColumnName("payment_status")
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

        builder.HasOne(order => order.Customer)
            .WithMany(customer => customer.SalesOrders)
            .HasForeignKey(order => order.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(order => order.OrderNumber)
            .IsUnique()
            .HasDatabaseName("ux_sales_orders_order_number");

        builder.HasIndex(order => order.CustomerId)
            .HasDatabaseName("ix_sales_orders_customer_id");

        builder.HasIndex(order => new
        {
            order.Status,
            order.OrderedAtUtc,
            order.Id
        })
            .IsDescending(false, true, true)
            .HasDatabaseName("ix_sales_orders_status_ordered_at_utc_id");

        builder.HasIndex(order => order.PaymentStatus)
            .HasDatabaseName("ix_sales_orders_payment_status");

        builder.HasIndex(order => new { order.OrderedAtUtc, order.Id })
            .IsDescending(true, true)
            .HasDatabaseName("ix_sales_orders_ordered_at_utc_id");
    }
}
