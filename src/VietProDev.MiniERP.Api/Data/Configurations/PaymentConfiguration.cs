using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable(
            "payments",
            table => table.HasCheckConstraint(
                "ck_payments_amount_positive",
                "\"amount\" > 0"));

        builder.HasKey(payment => payment.Id);

        builder.Property(payment => payment.Id)
            .HasColumnName("id");

        builder.Property(payment => payment.SalesOrderId)
            .HasColumnName("sales_order_id");

        builder.Property(payment => payment.Amount)
            .HasColumnName("amount")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(payment => payment.Method)
            .HasColumnName("method")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(payment => payment.ReferenceNumber)
            .HasColumnName("reference_number")
            .HasMaxLength(100);

        builder.Property(payment => payment.Note)
            .HasColumnName("note")
            .HasMaxLength(500);

        builder.Property(payment => payment.PaidAtUtc)
            .HasColumnName("paid_at_utc")
            .IsRequired();

        builder.Property(payment => payment.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .IsRequired();

        builder.HasOne(payment => payment.SalesOrder)
            .WithMany(order => order.Payments)
            .HasForeignKey(payment => payment.SalesOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(payment => payment.SalesOrderId)
            .HasDatabaseName("ix_payments_sales_order_id");

        builder.HasIndex(payment => payment.PaidAtUtc)
            .HasDatabaseName("ix_payments_paid_at_utc");

        builder.HasIndex(payment => payment.ReferenceNumber)
            .HasFilter("\"reference_number\" IS NOT NULL")
            .HasDatabaseName("ix_payments_reference_number");
    }
}
