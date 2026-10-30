using KuyumSmart.Domain.Transfers;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TransferRequestItemConfiguration : IEntityTypeConfiguration<TransferRequestItem>
{
    public void Configure(EntityTypeBuilder<TransferRequestItem> builder)
    {
        builder.Property(x => x.ProductCode).HasMaxLength(50);

        // Snapshotted weights (grams) — same precision as Product.GrossWeight/NetWeight (9,2),
        // so the snapshot is a faithful copy of the source column with no precision drift.
        builder.Property(x => x.GrossWeight).HasPrecision(9, 2);
        builder.Property(x => x.NetWeight).HasPrecision(9, 2);

        // No explicit index on TransferRequestId — EF auto-creates an index for FK columns.

        // Both Product and TransferRequest carry soft-delete + tenant global query filters,
        // but TransferRequestItem does not. Mark both relationships as optional at the EF model
        // level to suppress the startup warning without any schema change.
        // See docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md for the full rationale.
        builder.HasOne(x => x.Product).WithMany().IsRequired(false);
        builder.HasOne(x => x.TransferRequest).WithMany(r => r.Items).IsRequired(false);
    }
}
