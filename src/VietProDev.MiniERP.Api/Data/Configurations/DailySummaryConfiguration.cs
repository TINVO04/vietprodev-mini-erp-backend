using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class DailySummaryConfiguration : IEntityTypeConfiguration<DailySummary>
{
    public void Configure(EntityTypeBuilder<DailySummary> builder)
    {
        builder.ToTable(
            "daily_summaries",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_daily_summaries_revenue_non_negative",
                    "\"revenue\" >= 0");
                table.HasCheckConstraint(
                    "ck_daily_summaries_payment_count_non_negative",
                    "\"payment_count\" >= 0");
                table.HasCheckConstraint(
                    "ck_daily_summaries_confirmed_sales_order_count_non_negative",
                    "\"confirmed_sales_order_count\" >= 0");
                table.HasCheckConstraint(
                    "ck_daily_summaries_low_stock_product_count_non_negative",
                    "\"low_stock_product_count\" >= 0");
            });

        builder.HasKey(summary => summary.Id);

        builder.Property(summary => summary.Id)
            .HasColumnName("id");

        builder.Property(summary => summary.SummaryDate)
            .HasColumnName("summary_date")
            .HasColumnType("date")
            .IsRequired();

        builder.Property(summary => summary.Revenue)
            .HasColumnName("revenue")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(summary => summary.PaymentCount)
            .HasColumnName("payment_count")
            .IsRequired();

        builder.Property(summary => summary.ConfirmedSalesOrderCount)
            .HasColumnName("confirmed_sales_order_count")
            .IsRequired();

        builder.Property(summary => summary.LowStockProductCount)
            .HasColumnName("low_stock_product_count")
            .IsRequired();

        builder.Property(summary => summary.GeneratedAtUtc)
            .HasColumnName("generated_at_utc")
            .IsRequired();

        builder.HasIndex(summary => summary.SummaryDate)
            .IsUnique()
            .HasDatabaseName("ux_daily_summaries_summary_date");
    }
}
