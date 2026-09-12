using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// A declared starting point for one valuable's cost: what the shop holds, what it holds it at, and
/// the profit that declaring it realised.
/// </summary>
/// <remarks>
/// <para><b>Append-only.</b> A row is never edited — a new one supersedes it, and the current anchor
/// is the latest <see cref="EffectiveAt"/> for that valuable. The history is the audit: who moved the
/// basis, when, from what to what, and why. Editing in place would leave the one question nobody
/// could answer afterwards, which is where a period's profit went.</para>
///
/// <para><b>Per tenant, never per drawer.</b> Moving metal from the depo to the çekmece is not a
/// purchase, and a per-drawer basis would read it as one — the receiving drawer would "buy" at
/// today's rate while the sending one "sold", booking a profit on a transaction where nothing was
/// bought, sold, or earned. <c>VaultPositionMath</c> skips
/// <see cref="VaultMovementType.TransferIn"/> and <see cref="VaultMovementType.TransferOut"/> for the
/// same reason. Quantity lives in a drawer; cost belongs to the shop.</para>
///
/// <para><b>The opening balance and a period close are the same act.</b> Both say "as of now I hold
/// this much, at this cost, and everything before it is settled". Giving them separate entities would
/// be two code paths for one operation, one of which would eventually get the sign of the difference
/// wrong.</para>
///
/// <para><b>Everything is in has.</b> The screen types ₺/gram and reads ₺/gram, but the domain keeps
/// one scale — the same rule <c>SaleProfit</c> follows. A basis stored in money would need its own
/// currency column and would stop being comparable the moment a shop took dollars.</para>
/// </remarks>
public sealed class VaultCostBasis : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    // ── The valuable, as columns ──────────────────────────────────────────────
    public ValuableKind Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public Karat? Purity { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>The valuable this anchors. Computed from the columns; EF-ignored.</summary>
    public ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    /// <summary>
    /// The moment the anchor describes — what the screens print and what orders one anchor after
    /// another.
    /// </summary>
    /// <remarks>
    /// <b>Not what the replay cuts on.</b> That is <see cref="SettledThroughMovementId"/>; see there.
    /// </remarks>
    public DateTimeOffset EffectiveAt { get; private set; }

    /// <summary>
    /// The last movement this anchor accounts for. A replay applies everything written after it.
    /// </summary>
    /// <remarks>
    /// <para><b>The ledger's own order, not the clock's.</b> The cutoff used to be
    /// <see cref="EffectiveAt"/> against a movement's <c>OccurredAt</c>, and those are two different
    /// clocks: <c>OccurredAt</c> is when the deal was struck, which the seller may type. A fiş entered
    /// on Monday for Saturday's sale lands <i>before</i> an anchor declared on Sunday while its
    /// quantity is already in the drawer it was counted into — so the replay skipped it, the drawer
    /// did not, and the two disagreed about that valuable forever. Nothing corrects it either: the
    /// table is append-only, so the row stayed unreconciled until somebody declared a new basis, and
    /// the position screen suppressed its unit cost and its unrealised gain for as long as it did.</para>
    ///
    /// <para>An id is monotonic and belongs to the shop's own writing order, which is the order the
    /// balances were built in. The same change closes a narrower window on a busy counter — a sale
    /// completing between the balance read and the stamp — and one on the other side of it, a
    /// forward-dated entry that the balance already held and the replay applied a second time.</para>
    ///
    /// <para>Zero on the anchors that predate the column, which the migration backfills from the
    /// timestamps they were written with, and zero is also the honest answer for a shop whose ledger
    /// is empty: everything after movement zero is everything there is.</para>
    /// </remarks>
    public int SettledThroughMovementId { get; private set; }

    /// <summary>
    /// How much was held at <see cref="EffectiveAt"/>. Money, grams or pieces, like every other
    /// quantity in the module — and at the same precision as <see cref="VaultBalance.Quantity"/>, so
    /// an anchor can never be finer than the balance it is reconciled against.
    /// </summary>
    public decimal Quantity { get; private set; }

    /// <summary>What that whole quantity cost, in grams of fine gold.</summary>
    public decimal PureGoldCost { get; private set; }

    /// <summary>
    /// What writing this anchor realised: the gap between the old basis and the new one, signed.
    /// </summary>
    /// <remarks>
    /// <b>The difference is booked, never absorbed.</b> Raising the basis says the shop has banked
    /// that much of its unrealised gain; lowering it books a loss. Without this column a jeweler could
    /// erase a good month by typing a bigger number, or manufacture one by typing a smaller — and
    /// nothing downstream would disagree. Zero on a first anchor, which settles nothing because there
    /// was nothing before it.
    /// </remarks>
    public decimal RealizedPureGold { get; private set; }

    /// <summary>Why. Required — six months on, this is the only thing that explains the figure above.</summary>
    public string Reason { get; private set; } = string.Empty;

    /// <summary>
    /// What one unit was held at. Derived, never stored: two representations of one fact drift, and
    /// this one is exact from the pair above it.
    /// </summary>
    public decimal UnitCostPureGold => Quantity == 0m ? 0m : PureGoldCost / Quantity;

    /// <summary>
    /// This anchor as a position: what the shop says it holds, at what it says that cost, with
    /// nothing left unaccounted for.
    /// </summary>
    /// <remarks>
    /// <para><b>Settling is what an anchor is for.</b> A declaration answers the question an
    /// unpriced arrival left open, so the count of those goes to zero. That is the whole repair,
    /// and the reason the position screen sends a jeweler looking at a dash here.</para>
    ///
    /// <para>Written once and read twice — the command that declares an anchor moves the live
    /// position to it, and the seeder starts its replay from it. Two spellings would let a rebuilt
    /// position disagree with the one the shop had been keeping, over a figure nobody could check.</para>
    /// </remarks>
    public VaultPosition Settles => new(Quantity, PureGoldCost, UnsealedMovementCount: 0);

    private VaultCostBasis() { }

    /// <param name="previousPureGoldCost">
    /// What the valuable stood at immediately before this, or <c>null</c> when nothing has ever been
    /// declared for it. The caller replays the ledger to find it; the rule about what to do with it
    /// lives here.
    /// </param>
    /// <remarks>
    /// <b>The first declaration books nothing.</b> Saying what the shop already holds is an opening
    /// balance, not a period close: there is no earlier basis it moved away from, and the zero it
    /// would otherwise be measured against is the absence of an answer rather than an answer of
    /// nothing. Without this a shop entering its opening stock books the entire value of its vaults
    /// as profit earned on day one. That is why the parameter is nullable rather than a decimal that
    /// happens to be zero — the two cases are different facts and only one of them earns anything.
    /// </remarks>
    /// <param name="settledThroughMovementId">
    /// The newest movement the shop had written when <paramref name="quantity"/> was read — see
    /// <see cref="SettledThroughMovementId"/>. Zero for a ledger with nothing in it yet.
    /// </param>
    public static VaultCostBasis Declare(
        ValuableRef asset,
        DateTimeOffset effectiveAt,
        int settledThroughMovementId,
        decimal quantity,
        decimal pureGoldCost,
        decimal? previousPureGoldCost,
        string reason
    )
    {
        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        // Both may be zero — declaring an empty drawer is a real thing to say, and it is how a
        // valuable the shop has stopped carrying gets settled. Neither may be negative: a shop cannot
        // hold less than nothing, and metal cannot have cost less than nothing to acquire.
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);
        ArgumentOutOfRangeException.ThrowIfNegative(pureGoldCost);
        ArgumentOutOfRangeException.ThrowIfNegative(settledThroughMovementId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new VaultCostBasis
        {
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            EffectiveAt = effectiveAt,
            SettledThroughMovementId = settledThroughMovementId,
            Quantity = quantity,
            PureGoldCost = pureGoldCost,
            RealizedPureGold = previousPureGoldCost is { } before ? pureGoldCost - before : 0m,
            Reason = reason.Trim(),
        };
    }
}
