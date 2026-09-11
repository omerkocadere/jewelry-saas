using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// Where one valuable stands for this tenant right now: how much the ledger holds, and what it cost.
/// </summary>
/// <remarks>
/// <para><b>The cost's answer to <see cref="VaultBalance"/>.</b> Quantity has had a live row since the
/// beginning and the replay is checked against it; cost had none, so it was recomputed wherever it was
/// needed — by the position screen, by the cost reset, and not at all by the fiş, which measured a
/// payout against the shop's own price list instead. Three answers to one question is what a missing
/// row looks like, and the jeweler saw it as two different figures both labelled kâr.</para>
///
/// <para><b>Distinct from <see cref="VaultCostBasis"/>, and the pair is the point.</b> The anchor is
/// what a human declared and is append-only audit: who moved the basis, when, from what to what, and
/// why. This is what the ledger says now, and it is overwritten on every movement. Neither can stand
/// in for the other, and collapsing them would lose whichever question the survivor did not answer.</para>
///
/// <para><b>Per tenant, never per drawer.</b> Moving metal from the depo to the çekmece is not a
/// purchase, and a per-drawer cost would read it as one — the receiving drawer would "buy" at today's
/// rate while the sending one "sold", booking profit on a transaction where nothing was bought, sold
/// or earned. <c>VaultPositionMath.Apply</c> skips both transfer legs for the same reason. Quantity
/// lives in a drawer; cost belongs to the shop.</para>
///
/// <para><b>Derived state, and recoverable.</b> Everything here can be rebuilt from the newest anchor
/// and the movements after it — that is what <c>VaultPositionMath.Replay</c> is for now that it has
/// left the read path. A row that disagrees with the drawers is a bug to be repaired, never a figure
/// to be trusted over them.</para>
/// </remarks>
public sealed class VaultAssetPosition : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    // ── The valuable, as columns ──────────────────────────────────────────────
    public ValuableKind Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public Karat? Purity { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>The valuable this row stands for. Computed from the columns; EF-ignored.</summary>
    public ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    /// <summary>
    /// How much the movements say the shop holds, across every drawer. Money, grams or pieces.
    /// </summary>
    /// <remarks>
    /// <b>Not the authority on what is in a drawer</b> — <see cref="VaultBalance"/> is, and this is
    /// checked against the sum of them. It is here because a cost means nothing without the quantity
    /// it is the cost of: 17,800 has is an average of 0,890 over 20 grams and of 1,780 over ten.
    /// </remarks>
    public decimal Quantity { get; private set; }

    /// <summary>What that whole quantity cost, in grams of fine gold.</summary>
    public decimal PureGoldCost { get; private set; }

    /// <summary>
    /// Movements that <b>arrived</b> carrying no fine-gold figure, so this cost covers less than the
    /// quantity beside it.
    /// </summary>
    /// <remarks>
    /// Counted rather than treated as zero: zero would read as metal acquired for nothing and turn into
    /// invented profit the moment it left. While this is above zero the shop has no average worth
    /// quoting, and every caller is told so rather than handed a plausible number.
    /// </remarks>
    public int UnsealedMovementCount { get; private set; }

    /// <summary>
    /// SQL Server <c>rowversion</c> optimistic-concurrency token, for the same reason
    /// <see cref="VaultBalance.RowVersion"/> carries one.
    /// </summary>
    /// <remarks>
    /// <para><b>A lost update here is silent, which is what makes it worth a column.</b> A drawer that
    /// loses a race reports a quantity a jeweler can walk over and count; a cost that loses one is
    /// wrong in grams nobody can weigh, and every payout measured against it books the wrong kâr
    /// until somebody replays the ledger. The reset declares a basis from a snapshot it read a moment
    /// earlier, and a fiş completing in between would be overwritten by it — the movement stays in the
    /// ledger, so the row and the movements that built it disagree for good.</para>
    ///
    /// <para><b>Every writer already answers for it.</b> The handlers that post through
    /// <c>VaultPosting</c> catch <see cref="Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException"/>
    /// and return <c>VaultErrors.BalanceChanged</c>; without this token the database had nothing to
    /// refuse them with, so the catch they were written with never fired for the cost half of the
    /// write. Inserts are unaffected — EF raises no concurrency exception when adding a row, which is
    /// why <c>VaultPositionSeeder</c> needs nothing.</para>
    /// </remarks>
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>This row as the arithmetic sees it.</summary>
    public VaultPosition Snapshot => new(Quantity, PureGoldCost, UnsealedMovementCount);

    private VaultAssetPosition() { }

    /// <exception cref="ArgumentException"><paramref name="asset"/> does not describe a valuable.</exception>
    public static VaultAssetPosition Open(ValuableRef asset)
    {
        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        return new VaultAssetPosition
        {
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
        };
    }

    /// <summary>Takes back the result of <see cref="VaultPositionMath.Apply"/>.</summary>
    /// <remarks>
    /// <b>The only writer, and it takes all three fields at once.</b> A setter per field would let a
    /// caller advance the quantity and forget the cost, which is precisely the inconsistency this row
    /// exists to prevent — and the caller would be right to think it had finished.
    /// </remarks>
    public void Set(VaultPosition position)
    {
        Quantity = position.Quantity;
        PureGoldCost = position.PureGoldCost;
        UnsealedMovementCount = position.UnsealedMovementCount;
    }
}
