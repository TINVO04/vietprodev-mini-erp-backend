using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");

        builder.HasKey(product => product.Id);

        builder.Property(product => product.Id)
            .HasColumnName("id");

        builder.Property(product => product.Name)
            .HasColumnName("name")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(product => product.Sku)
            .HasColumnName("sku")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(product => product.Description)
            .HasColumnName("description")
            .HasMaxLength(1000);

        builder.Property(product => product.CostPrice)
            .HasColumnName("cost_price")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(product => product.SellingPrice)
            .HasColumnName("selling_price")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(product => product.IsActive)
            .HasColumnName("is_active")
            .IsRequired();

        builder.Property(product => product.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .IsRequired();

        builder.Property(product => product.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .IsRequired();

        builder.Property(product => product.CategoryId)
            .HasColumnName("category_id");

        builder.Property(product => product.UnitId)
            .HasColumnName("unit_id");

        builder.HasOne(product => product.Category)
            .WithMany(category => category.Products)
            .HasForeignKey(product => product.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(product => product.Unit)
            .WithMany(unit => unit.Products)
            .HasForeignKey(product => product.UnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(product => product.Sku)
            .IsUnique()
            .HasDatabaseName("ux_products_sku");

        builder.HasIndex(product => new { product.Name, product.Id })
            .HasFilter("\"is_active\"")
            .HasDatabaseName("ix_products_active_name_id");

        builder.HasIndex(product => new
        {
            product.CategoryId,
            product.Name,
            product.Id
        })
            .HasFilter("\"is_active\"")
            .HasDatabaseName("ix_products_active_category_name_id");

        builder.HasIndex(product => product.UnitId)
            .HasDatabaseName("ix_products_unit_id");
    }
}
