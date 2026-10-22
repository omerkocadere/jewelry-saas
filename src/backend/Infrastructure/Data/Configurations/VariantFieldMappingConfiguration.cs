using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VariantFieldMappingConfiguration : IEntityTypeConfiguration<VariantFieldMapping>
{
    public void Configure(EntityTypeBuilder<VariantFieldMapping> builder)
    {
        // ikas's type name is an identifier, matched ordinally everywhere in code: "STİL" and "Stil" are two types in a
        // live store. The database's case-insensitive Turkish collation would call them one and refuse the second row.
        builder
            .Property(m => m.VariantTypeName)
            .HasMaxLength(VariantFieldMapping.NameMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        builder.HasIndex(m => new { m.TenantId, m.VariantTypeName }).IsUnique();
    }
}
