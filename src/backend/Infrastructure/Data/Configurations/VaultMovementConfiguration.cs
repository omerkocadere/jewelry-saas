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

        // A movement priced in money must carry what that money was worth in has. The rate it happened
        // at is the one figure on the row nothing can work out again afterwards, so a row that lost it
        // has lost it for good — which is why VaultPosting refuses one and why the table refuses it
        // too: the application is not the only thing that can write here.
        //
        // Three exemptions, each the same one the application makes. A transfer moves metal between the
        // shop's own drawers and changes no cost; a reversal undoes a movement that may itself have
        // gone unstamped, and refusing it would leave a legacy fiş impossible to cancel; a count
        // adjustment is settled in has on both sides and answers with a zero rather than a silence.
        //
        // Added WITH NOCHECK in the migration: rows written before the seal existed carry no rate and
        // no history can supply one, so they stay as they are. `null` there is the honest record of a
        // shop that had no feed, and inventing a figure to satisfy a constraint is the one thing this
        // column exists to prevent.
        builder.ToTable(t =>
            t.HasCheckConstraint(
                "CK_VaultMovements_ValuedWhenPriced",
                "[ValuationCurrency] IS NULL OR [PureGoldValue] IS NOT NULL OR [MovementType] IN (4, 5, 6, 10)"
            )
        );

        // A movement priced in money must carry what that money was worth in has. The rate it happened
        // at is the one figure on the row that nothing can work out again afterwards, so a row written
        // without it has lost it for good — which is why VaultPosting refuses one, and why the table
        // refuses it too: an application is not the only thing that ever writes to a database.
        //
        // Silence is not the same as absence, and the first clause is what says so. A movement with no
        // ValuationCurrency was never priced in money at all — an opening balance is a declaration of
        // what is in the drawer, not a purchase — and demanding a figure there would mean inventing
        // money for a movement that involved none. What this forbids is a movement that HAD a price and
        // lost what it was worth.
        //
        // Three types are exempt, each the exemption the application already makes. A transfer moves
        // metal between the shop's own drawers and changes no cost; a reversal undoes a movement that
        // may itself have gone unstamped, and refusing it would leave a legacy fiş impossible to
        // cancel; a count is settled in has on both sides and answers with a zero rather than a rate.
        builder.ToTable(t =>
            t.HasCheckConstraint(
                "CK_VaultMovements_ValuedWhenPriced",
                "[ValuationCurrency] IS NULL OR [PureGoldValue] IS NOT NULL OR [MovementType] IN (4, 5, 6, 10)"
            )
        );

        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(m => m.VaultId)
            // The ledger outlives the drawer's usefulness. A drawer is closed, never deleted out from
            // under the movements that explain where its contents went.
            .OnDelete(DeleteBehavior.Restrict);
    }
}
