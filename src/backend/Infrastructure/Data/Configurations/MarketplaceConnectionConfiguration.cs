using KuyumSmart.Domain.Marketplace;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class MarketplaceConnectionConfiguration : IEntityTypeConfiguration<MarketplaceConnection>
{
    public void Configure(EntityTypeBuilder<MarketplaceConnection> builder)
    {
        builder.Property(c => c.ClientId).HasMaxLength(200);

        // "v1." + base64url(12 + secret + 16): a 500-character secret stays well inside this.
        builder.Property(c => c.ProtectedClientSecret).HasMaxLength(1000);

        // One connection per tenant per channel. The composite also serves a bare WHERE TenantId = @t as its
        // left prefix, so EntityIndexConventions adds no standalone one.
        builder.HasIndex(c => new { c.TenantId, c.Channel }).IsUnique();
    }
}
