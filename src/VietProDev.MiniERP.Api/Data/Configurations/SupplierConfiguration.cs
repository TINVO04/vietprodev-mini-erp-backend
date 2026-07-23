using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers");

        builder.HasKey(supplier => supplier.Id);

        builder.Property(supplier => supplier.Id)
            .HasColumnName("id");

        builder.Property(supplier => supplier.Name)
            .HasColumnName("name")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(supplier => supplier.Email)
            .HasColumnName("email")
            .HasMaxLength(255);

        builder.Property(supplier => supplier.Phone)
            .HasColumnName("phone")
            .HasMaxLength(30);

        builder.Property(supplier => supplier.Address)
            .HasColumnName("address")
            .HasMaxLength(500);

        builder.Property(supplier => supplier.IsActive)
            .HasColumnName("is_active")
            .IsRequired();

        builder.Property(supplier => supplier.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .IsRequired();

        builder.Property(supplier => supplier.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .IsRequired();

        builder.HasIndex(supplier => supplier.Phone)
            .IsUnique()
            .HasFilter("\"phone\" IS NOT NULL")
            .HasDatabaseName("ux_suppliers_phone");

        builder.HasIndex(supplier => supplier.Name)
            .HasDatabaseName("ix_suppliers_name");
    }
}
