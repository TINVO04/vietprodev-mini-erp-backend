using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Data.Configurations;

public sealed class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> builder)
    {
        builder.ToTable("units");

        builder.HasKey(unit => unit.Id);

        builder.Property(unit => unit.Id)
            .HasColumnName("id");

        builder.Property(unit => unit.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(unit => unit.Symbol)
            .HasColumnName("symbol")
            .HasMaxLength(20);

        builder.Property(unit => unit.IsActive)
            .HasColumnName("is_active")
            .IsRequired();

        builder.HasIndex(unit => unit.Name)
            .IsUnique()
            .HasDatabaseName("ux_units_name");
    }
}
