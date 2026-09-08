using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultMovementConfiguration : IEntityTypeConfiguration<VaultMovement>
{
    public void Configure(EntityTypeBuilder<VaultMovement> builder)
    {
        builder.Ignore(m => m.Asset);
        builder.Property(m => m.Description).HasMaxLength(500);
        builder.Property(m => m.ActorFullName).HasMaxLength(200);

        // The has seal. Rate at (18,4) like every other rate in the module; the value it produces at
        // (12,3) like every other computed fine-metal weight. All nullable: a movement with no
        // price cannot be valued at all.
        //
        // PureGoldValue is what the drawer paid; CostBasisPureGold is what it gave up, and the two
        // part company whenever the shop takes something in under its own book value.
        builder.Property(m => m.PureGoldRate).HasPrecision(18, 4);
        // The enum, stored as an int. No default: an older row has no rate, and so no source either.
        builder.Property(m => m.PureGoldRateSource).HasConversion<int>();
        builder.Property(m => m.PureGoldValue).HasPrecision(12, 3);
        builder.Property(m => m.CostBasisPureGold).HasPrecision(12, 3);
        builder.Property(m => m.RealizedProfitPureGold).HasPrecision(12, 3);

        // A drawer's history is "this drawer, newest first" — the one query this table exists to serve.
        // Id is in the key and the four discriminators ride along because the running balance now
        // sums *every* valuable newer than a page in one grouped read, where it used to take one
        // scalar for the single valuable a filter had named. That read seeks the drawer and ranges on
        // the date — zero rows on an unfiltered first page, since nothing is newer than the top row —
        // and the included columns are what keep it from leaving the index to find out which valuable
        // each row moved. The asset index below cannot serve it: its date column sits behind four
        // unconstrained ones, so the range degrades into a scan of everything the drawer ever did.
        builder
            .HasIndex(m => new
            {
                m.VaultId,
                m.OccurredAt,
                m.Id,
            })
            .IncludeProperties(m => new
            {
                m.Kind,
                m.Currency,
                m.Purity,
                m.GoldCoinId,
                m.Quantity,
            });

        // Cancelling a document has to find the movements it produced, to reverse them.
        builder.HasIndex(m => new { m.TenantId, m.SourceKind, m.SourceId }).HasFilter("[SourceId] IS NOT NULL");

        // "This drawer, this valuable, newest first" — the history screen's asset filter and the
        // running balance's scalar. The (VaultId, OccurredAt) index above cannot serve it: it seeks
        // the drawer and ranges on the date, so the four discriminator columns become a key lookup
        // per row, and the scalar behind a late page would do one for every movement the drawer has
        // ever seen. Quantity is included so the SUM never leaves the index; Id is in the key because
        // it breaks the tie between two movements that share a second, which every multi-line fiş
        // produces and which the balance walk depends on.
        builder
            .HasIndex(m => new
            {
                m.VaultId,
                m.Kind,
                m.Currency,
                m.Purity,
                m.GoldCoinId,
                m.OccurredAt,
                m.Id,
            })
            .IncludeProperties(m => m.Quantity);

        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(m => m.VaultId)
            // The ledger outlives the drawer's usefulness. A drawer is closed, never deleted out from
            // under the movements that explain where its contents went.
            .OnDelete(DeleteBehavior.Restrict);
    }
}
