using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");

        builder.HasKey(customer => customer.Id);

        builder.Property(customer => customer.Id)
            .HasColumnName("id");

        builder.Property(customer => customer.Name)
            .HasColumnName("name")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(customer => customer.Email)
            .HasColumnName("email")
            .HasMaxLength(255);

        builder.Property(customer => customer.Phone)
            .HasColumnName("phone")
            .HasMaxLength(30);

        builder.Property(customer => customer.Address)
            .HasColumnName("address")
            .HasMaxLength(500);

        builder.Property(customer => customer.IsActive)
            .HasColumnName("is_active")
            .IsRequired();

        builder.Property(customer => customer.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .IsRequired();

        builder.Property(customer => customer.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .IsRequired();

        builder.HasIndex(customer => customer.Phone)
            .IsUnique()
            .HasFilter("\"phone\" IS NOT NULL")
            .HasDatabaseName("ux_customers_phone");

        builder.HasIndex(customer => new { customer.Name, customer.Id })
            .HasFilter("\"is_active\"")
            .HasDatabaseName("ix_customers_active_name_id");
    }
}
