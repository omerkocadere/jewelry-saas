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

        // The piece carries the soft-delete filter and the item does not: optional at the EF model level only, so an
        // item read with its piece keeps a binned one. The column stays NOT NULL. The request's side is configured
        // with the request (TransferRequestConfiguration). → docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md
        builder.HasOne(x => x.Product).WithMany().IsRequired(false);
    }
}
