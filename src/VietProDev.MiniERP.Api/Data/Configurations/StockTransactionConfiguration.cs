using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class StockTransactionConfiguration : IEntityTypeConfiguration<StockTransaction>
{
    public void Configure(EntityTypeBuilder<StockTransaction> builder)
    {
        builder.ToTable(
            "stock_transactions",
            table => table.HasCheckConstraint(
                "ck_stock_transactions_quantity_positive",
                "\"quantity\" > 0"));

        builder.HasKey(transaction => transaction.Id);

        builder.Property(transaction => transaction.Id)
            .HasColumnName("id");

        builder.Property(transaction => transaction.ProductId)
            .HasColumnName("product_id");

        builder.Property(transaction => transaction.Type)
            .HasColumnName("type")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(transaction => transaction.Quantity)
            .HasColumnName("quantity")
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(transaction => transaction.Reason)
            .HasColumnName("reason")
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(transaction => transaction.ReferenceType)
            .HasColumnName("reference_type")
            .HasMaxLength(50);

        builder.Property(transaction => transaction.ReferenceId)
            .HasColumnName("reference_id");

        builder.Property(transaction => transaction.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .IsRequired();

        builder.HasOne(transaction => transaction.Product)
            .WithMany(product => product.StockTransactions)
            .HasForeignKey(transaction => transaction.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(transaction => transaction.ProductId)
            .HasDatabaseName("ix_stock_transactions_product_id");

        builder.HasIndex(transaction => transaction.CreatedAtUtc)
            .HasDatabaseName("ix_stock_transactions_created_at_utc");

        builder.HasIndex(transaction => new { transaction.ReferenceType, transaction.ReferenceId })
            .HasDatabaseName("ix_stock_transactions_reference");
    }
}
