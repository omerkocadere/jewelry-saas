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
        builder
            .HasIndex(m => new
            {
                m.TenantId,
                m.SourceKind,
                m.SourceId,
            })
            .HasFilter("[SourceId] IS NOT NULL");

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

        // Two rules with one subject: a movement answers for the metal it moved. Both are kept by the
        // server already — the table keeps them too because an application is not the only thing that
        // ever writes to a database.
        //
        // ValuedWhenPriced: a movement priced in money must carry what that money was worth in has. The
        // rate it happened at is the one figure on the row that nothing can work out again afterwards,
        // so a row written without it has lost it for good. Silence is not absence, and the first
        // clause keeps them apart — a movement with no ValuationCurrency agreed no price at all, and
        // demanding a figure there would invent money for a movement that involved none. What this
        // forbids is a movement that HAD a price and lost what it was worth.
        //
        // CostedWhenArriving: anything the drawer takes in must say what it cost. This is the more
        // expensive of the two to get wrong. An unpriced arrival does not merely lose its own figure —
        // it makes that valuable's whole average unanswerable, so every later departure of it goes
        // uncosted until somebody declares a new basis. Eight rows here were written that shape before
        // the validator refused it, and fişes a week later still printed a blank where a profit
        // belonged; see HandPostedArrivalTests.
        //
        // Direction is read off the sign rather than a second list of types, which is the convention
        // VaultMovementType already states: positive means the drawer holds more.
        //
        // Neither can be a NOT NULL column. A transfer leg and a reversal genuinely carry no figure of
        // their own, and a zero standing in for the silence would say the metal was acquired for
        // nothing — which becomes invented profit the moment it leaves; see
        // VaultPositionMath.CarryingUnitCost.
        //
        // Nothing in either expression is typed out: the column names come from the properties and the
        // exempt values from the enum, so renaming or renumbering either moves both with it. A
        // hand-written "IN (4, 5, 10)" is a second copy of the enum that no build ever checks.
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_VaultMovements_ValuedWhenPriced", ValuedWhenPriced);
            t.HasCheckConstraint("CK_VaultMovements_CostedWhenArriving", CostedWhenArriving);
        });

        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(m => m.VaultId)
            // The ledger outlives the drawer's usefulness. A drawer is closed, never deleted out from
            // under the movements that explain where its contents went.
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>A movement that had a price must carry what that price was worth in has.</summary>
    private static string ValuedWhenPriced =>
        $"[{nameof(VaultMovement.ValuationCurrency)}] IS NULL "
        + $"OR [{nameof(VaultMovement.PureGoldValue)}] IS NOT NULL "
        + $"OR ({ExemptByType})";

    /// <summary>Anything the drawer takes in must say what it cost, or say that it cannot.</summary>
    /// <remarks>
    /// <b>A count is exempt here and nowhere else.</b> A surplus enters at the average the drawer
    /// already holds, and a shop that holds none of that valuable has no average — so
    /// <c>VaultMovement.Adjust</c> records null and means it. Demanding a figure refused the whole
    /// count sheet over a line nothing could cost, with no reachable cure:
    /// <c>ResetVaultCostBasis</c> will not name a cost for something the drawers do not hold, which
    /// is precisely the state the refused count was there to end. The position marks the valuable
    /// unsealed instead, which is the honest answer and one the screen already states.
    /// </remarks>
    private static string CostedWhenArriving =>
        $"[{nameof(VaultMovement.Quantity)}] <= 0 "
        + $"OR [{nameof(VaultMovement.CostBasisPureGold)}] IS NOT NULL "
        + $"OR ({ExemptByType}) "
        + $"OR [{nameof(VaultMovement.MovementType)}] = {(int)VaultMovementType.CountAdjustment}";

    /// <summary>
    /// What neither seal can be demanded of, spelled once and on the same axis the application uses.
    /// </summary>
    /// <remarks>
    /// <para><b>A transfer is exempt by its <see cref="VaultMovement.SourceKind"/>, not by its two
    /// movement types</b>, and the two spellings are not equivalent — <c>VaultPosting.ApplyAsync</c>
    /// says so in as many words. A transfer has three legs and only two of them are called
    /// <c>TransferIn</c>/<c>TransferOut</c>: a refused or cancelled one returns to the source spelled
    /// <c>Reversal</c>. Written on the types, this constraint was simultaneously wider than the
    /// application's rule on one axis and narrower on another, and a fourth leg — or a
    /// <c>Reversal</c> whose source is not a transfer — would have split them with nothing to catch
    /// it but a 500 from a constraint violation with no domain error behind it.</para>
    ///
    /// <para><b>A reversal stays exempt by type</b>, because what exempts it in the application is
    /// <c>MovementBasis.Carried</c> — a seal carried from the movement being undone — and that is a
    /// decision at the call site with no column to check. Refusing it would leave a legacy fiş
    /// impossible to cancel.</para>
    ///
    /// <para><b>A count is deliberately absent from this pair</b>, because the two constraints do not
    /// need the same thing of it. <c>VaultMovement.Adjust</c> writes a zero <i>value</i> — a count
    /// sold to nobody and bought from nobody — so it satisfies <see cref="ValuedWhenPriced"/> on its
    /// own and an exemption there would only be a wider hole. Its <i>cost</i> is another matter, and
    /// <see cref="CostedWhenArriving"/> names the count itself for that one reason.</para>
    /// </remarks>
    private static string ExemptByType =>
        $"[{nameof(VaultMovement.SourceKind)}] = {(int)VaultSourceKind.VaultTransfer} "
        + $"OR [{nameof(VaultMovement.MovementType)}] = {(int)VaultMovementType.Reversal}";
}
