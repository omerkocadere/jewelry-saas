using KuyumSmart.Domain.Sales;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SaleDocumentCounterConfiguration : IEntityTypeConfiguration<SaleDocumentCounter>
{
    public void Configure(EntityTypeBuilder<SaleDocumentCounter> builder)
    {
        builder.HasKey(c => new { c.TenantId, c.Year });
    }
}
