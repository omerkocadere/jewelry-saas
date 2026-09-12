using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// One immutable movement in a drawer's history (kasa hareketi).
/// </summary>
/// <remarks>
/// <para>Movements are never edited or deleted — a mistake is corrected by recording the opposite
/// movement. That is what lets a drawer's contents be reconstructed for any moment, and what makes a
/// morning count something you can explain rather than merely disagree with.</para>
///
/// <para>Signed by <see cref="VaultMovementTypeExtensions.NaturalSign"/>: positive means the drawer
/// holds more. <see cref="Create"/> is the only way in, and it refuses a quantity whose sign
/// contradicts its type.</para>
///
/// <para>The valuable is persisted as its four plain columns and exposed as
/// <see cref="Asset"/>, which EF ignores — the same shape <see cref="VaultBalance"/> uses, so a
/// movement can find its matching balance row by equality.</para>
/// </remarks>
public sealed class VaultMovement : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int VaultId { get; private set; }

    // ── The valuable, as columns ──────────────────────────────────────────────
    public ValuableKind Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public Karat? Purity { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>The valuable this movement is of. Computed from the columns; EF-ignored.</summary>
    public ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    /// <summary>
    /// Signed: positive means the drawer holds more afterwards. Never zero. Money, grams or pieces
    /// depending on <see cref="Kind"/>.
    /// </summary>
    public decimal Quantity { get; private set; }

    public VaultMovementType MovementType { get; private set; }

    /// <summary>The document this movement came from, when it came from one.</summary>
    public VaultSourceKind SourceKind { get; private set; }

    public int? SourceId { get; private set; }

    /// <summary>What one unit was priced at, when a price was agreed. Negotiated — not re-derivable.</summary>
    public decimal? UnitPrice { get; private set; }

    /// <summary>What the line was worth in <see cref="ValuationCurrency"/>.</summary>
    public decimal? Amount { get; private set; }

    /// <summary>The money <see cref="Amount"/> is expressed in. Never a metal unit.</summary>
    public SettlementUnit? ValuationCurrency { get; private set; }

    // ── The has seal. See Stamp. ──────────────────────────────────────────────
    /// <summary>
    /// The has gram rate at the moment this movement happened, in <see cref="ValuationCurrency"/>.
    /// </summary>
    /// <remarks>
    /// <b>Recorded because it cannot be recovered.</b> Everything else on this row can be worked out
    /// again from the document behind it; a rate cannot. Left unstamped, the only way to ask later what
    /// the shop gained or lost on the cash in a drawer is to guess a historical rate per movement, and
    /// a guess produces a plausible number nobody can check. Same reason
    /// <c>SaleDocument.CurrentAccountRate</c> exists.
    /// </remarks>
    public decimal? PureGoldRate { get; private set; }

    /// <summary>
    /// Where <see cref="PureGoldRate"/> came from. <c>null</c> whenever the rate is.
    /// </summary>
    /// <remarks>
    /// So that a typed rate is never taken for one the feed gave. This row's kâr figures are computed
    /// from that number, and whoever reads them is entitled to know when they rest on a figure
    /// somebody wrote down.
    /// </remarks>
    public PureGoldRateSource? PureGoldRateSource { get; private set; }

    /// <summary>
    /// <see cref="Amount"/> in grams of fine gold at <see cref="PureGoldRate"/> — what this movement was
    /// worth in metal when it moved.
    /// </summary>
    /// <remarks>
    /// <para><b>What was paid, not what is inside.</b> On a hurda coming in this is the has the shop
    /// gave up for it, which is a different number from the fine gold the metal physically carries —
    /// that one is <c>PureMetal</c>'s answer and the drawer already totals it in
    /// <c>VaultHoldings</c>. Reading one as the other is the mistake that once booked a whole silver
    /// drawer into the shop's gold position.</para>
    ///
    /// <para><c>null</c> whenever <see cref="Amount"/> or <see cref="ValuationCurrency"/> is — a
    /// movement with no price cannot be valued, and inventing a figure would be worse than leaving the
    /// question open.</para>
    /// </remarks>
    public decimal? PureGoldValue { get; private set; }

    /// <summary>
    /// What the drawer gave up for this, in grams of fine gold — the figure a position report measures
    /// its average cost against.
    /// </summary>
    /// <remarks>
    /// <para><b>Usually the same as <see cref="PureGoldValue"/>, and deliberately not always.</b> When
    /// the shop takes something in below its own book value, the fiş has already booked that discount
    /// as profit (<c>SaleDocumentTender.ProfitPureGoldGrams</c>). Carrying what was <i>paid</i> into
    /// the drawer would then earn it a second time when the metal leaves: 2,60 g of 14K bought for
    /// 10.000 ₺ against a 10.374 ₺ book value holds 1,521 g of fine gold, and against a 1,429 g basis
    /// that reads as 0,092 g of profit still to come — of which 0,053 is already on the fiş. Against
    /// the book value's 1,482 g it reads as 0,039, which is the refining margin and the only part
    /// genuinely still unearned.</para>
    ///
    /// <para><b>Nor the metal's own fine content</b>, which is the other way a reader corrects this:
    /// a drawer ought to hold what is physically in it. Carrying 1,521 leaves the sale nothing to
    /// realise, and the shop's fifteen-milyem margin never becomes profit at all. Only one value
    /// balances, and it is the standard the fiş measured against — the two profits sum to
    /// <c>fetched − paid</c> exactly when <c>basis == standard</c>, which is the whole of the
    /// algebra. <c>Tests/Vaults/MetalRoundTripTests</c> pins it, including both wrong answers.</para>
    ///
    /// <para><b>Meaningful both ways, and one sentence covers them.</b> This is what the drawer gave
    /// up. Coming in that is what the valuable cost; going out it is what was relieved from the
    /// drawer's average — <c>VaultPositionMath.Apply</c> works it out and <see cref="Relieve"/>
    /// records it. Historical outgoing rows carry the movement's own value here, which under this
    /// rule reads as "relieved exactly what it fetched", a profit of nothing — which is what the app
    /// reported at the time. Nothing had to be rewritten to make that true.</para>
    /// </remarks>
    public decimal? CostBasisPureGold { get; private set; }

    /// <summary>
    /// What this movement earned the shop, in grams of fine gold. Signed: negative is a loss.
    /// </summary>
    /// <remarks>
    /// <para><b>The drawer earns by giving up less than it took, whichever way the metal moved.</b>
    /// One rule, read in the direction of travel: <c>CostBasis − PureGoldValue</c> coming in, the
    /// reverse going out. Taking hurda in under the shop's own milyem earns the gap; paying out cash
    /// that came in when gold was dearer earns what the rate did while the shop held it. Those are the
    /// two figures the trade already reads on a fiş, and they were never in one column before.</para>
    ///
    /// <para><b>Stored rather than subtracted on read</b>, for the reason
    /// <c>SaleDocumentItem.ProfitPureGoldGrams</c> is: the reports sum it in SQL, and a subtraction
    /// written there would round in the database while every figure beside it rounded in C#.</para>
    ///
    /// <para><c>null</c> when the movement could not be valued — a feed outage on the way out leaves
    /// what was relieved known and what it fetched unknown. <b>Never zero for unknown:</b> zero is a
    /// real answer and means the shop broke even.</para>
    /// </remarks>
    public decimal? RealizedProfitPureGold { get; private set; }

    public string? Description { get; private set; }

    /// <summary>When it happened at the counter — not when the row was written.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    public int? ActorId { get; private set; }

    /// <summary>
    /// Snapshot of who recorded it. Denormalised on purpose: the drawer's history has to keep reading
    /// correctly after the seller leaves and their user row is soft-deleted.
    /// </summary>
    public string ActorFullName { get; private set; } = string.Empty;

    private VaultMovement() { }

    /// <param name="quantity">
    /// A positive magnitude — "two çeyrek out", not "−2 çeyrek". Direction never travels in the sign.
    /// </param>
    /// <param name="direction">
    /// Required for the two types that go both ways — <see cref="VaultMovementType.CountAdjustment"/>
    /// and <see cref="VaultMovementType.Reversal"/>, which travels whichever way the movement it
    /// undoes did not. Ignored — and therefore best omitted — for every other type, whose direction is
    /// fixed by what it is. The pair is exactly <see cref="VaultMovementTypeExtensions.NaturalSign"/>'s
    /// null branch, and omitting it for either throws rather than guessing a way for metal to go.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="asset"/> does not describe a valuable. A row claiming 22-karat dollars has no
    /// price, no fine weight and no place on a count sheet, so it must not reach a drawer at all.
    /// </exception>
    public static VaultMovement Create(
        int vaultId,
        ValuableRef asset,
        decimal quantity,
        VaultMovementType movementType,
        VaultMovementContext context,
        VaultDirection? direction = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(vaultId);

        // A zero movement moves no balance and only adds a line to the drawer's history; a negative
        // one means the caller is smuggling direction in the sign, which this signature exists to stop.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        // Money is its own price. A caller that names no amount for cash is not withholding a
        // judgement — there is none to make — and the consequence of letting it through is out of
        // all proportion: an unpriced arrival cannot be sealed, an unsealed arrival marks the
        // drawer's whole position for that currency incomplete, and from then on every payout out
        // of it books no profit at all. A hand-posted ₺5.000 collection did exactly that, and the
        // ledger went on stamping each payout with a profit the fiş refused to record.
        var priced =
            asset.Kind == ValuableKind.Cash && context.Amount is null
                ? context with
                {
                    UnitPrice = 1m,
                    Amount = quantity,
                    Currency = context.Currency ?? asset.Currency,
                }
                : context;

        return new VaultMovement
        {
            VaultId = vaultId,
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = SignOf(movementType, direction) * quantity,
            MovementType = movementType,
            SourceKind = priced.SourceKind,
            SourceId = priced.SourceId,
            UnitPrice = priced.UnitPrice,
            Amount = priced.Amount,
            ValuationCurrency = priced.Currency,
            Description = priced.Description,
            OccurredAt = priced.OccurredAt,
            ActorId = priced.ActorId,
            ActorFullName = priced.ActorFullName,
        };
    }

    /// <summary>
    /// Seals what this movement was worth in fine gold at the moment it moved, and what it cost.
    /// </summary>
    /// <param name="seal">
    /// Today's figures — <see cref="MovementBasis.Market"/> or <see cref="MovementBasis.AtStandard"/>.
    /// A seal with no rate leaves the movement unstamped rather than guessing one.
    /// </param>
    /// <remarks>
    /// <para>Applied by <c>VaultPosting</c>, the drawer's single writer, so no caller has to remember.
    /// A movement whose <see cref="Amount"/> or <see cref="ValuationCurrency"/> is null keeps a null
    /// stamp: there is nothing to value.</para>
    ///
    /// <para><see cref="CostBasisPureGold"/> falls back to what was paid, which is the ordinary case
    /// and the whole of it for cash. Only a line the shop valued for itself — scrap under its milyem,
    /// a coin taken under the day's buying price — arrives with a figure of its own.</para>
    ///
    /// <para><b>An earlier movement's seal never comes through here</b> — that is
    /// <see cref="Restamp"/>, and the split is the point. The fallback above is right for a figure
    /// being worked out now and wrong for one being copied: a departure that could report no basis
    /// carries a null, and falling back turned that null into the line's market value, so cancelling
    /// the fiş put back a different number than it took.</para>
    ///
    /// <para><b>Only the incoming half is finished here.</b> What a movement gives up on the way out
    /// is not known until the drawer's position has been asked, so that half is <see cref="Relieve"/>
    /// and runs a moment later.</para>
    /// </remarks>
    public void Stamp(MovementSeal seal)
    {
        if (!TryStampRate(seal))
            return;

        CostBasisPureGold = seal.CostBasisPureGold ?? PureGoldValue;

        // What the drawer gave up, less what it got — read in the direction of travel.
        RealizedProfitPureGold = CostBasisPureGold is { } basis && PureGoldValue is { } value ? basis - value : null;
    }

    /// <summary>
    /// Seals a reversal under the seal of the movement it undoes — <see cref="MovementBasis.CarriedFrom"/>.
    /// </summary>
    /// <param name="carried">
    /// The original's own figures, with its profit already negated. Applied verbatim, <c>null</c>s
    /// included: reversing an unstamped movement leaves the reversal unstamped, which is the honest
    /// outcome and the only one that lets a legacy fiş be cancelled at all.
    /// </param>
    /// <remarks>
    /// <para><b>Verbatim is the whole rule, and it is why this is not <see cref="Stamp"/> with a
    /// flag.</b> An undo must move the position by the exact negative of what the original moved it
    /// by. Every re-derivation available here — today's rate, this row's own amount, the drawer's
    /// current average — produces a number that is nearly right, and "nearly" is a cost basis that
    /// drifts once per voided fiş with nothing on any screen to show it.</para>
    ///
    /// <para><see cref="PureGoldValue"/> is the one figure recomputed, from this row's own
    /// <see cref="Amount"/> at the carried rate. Same inputs and same rounding as the original, so it
    /// lands on the same number — and it keeps the row internally consistent rather than carrying a
    /// value its own amount and rate do not produce.</para>
    /// </remarks>
    public void Restamp(MovementSeal carried)
    {
        if (!TryStampRate(carried))
            return;

        CostBasisPureGold = carried.CostBasisPureGold;
        RealizedProfitPureGold = carried.RealizedProfitPureGold;
    }

    /// <summary>
    /// The half both sealing paths share: the rate, where it came from, and what the line was worth.
    /// </summary>
    /// <returns><c>false</c> when there was nothing to value, leaving the movement untouched.</returns>
    private bool TryStampRate(MovementSeal seal)
    {
        if (Amount is not { } amount || ValuationCurrency is null || seal.PureGoldRate is not { } rate || rate <= 0m)
            return false;

        PureGoldRate = rate;
        PureGoldRateSource = seal.RateSource;
        PureGoldValue = InPureGold(amount, rate);

        return true;
    }

    /// <summary>
    /// Records a count adjustment, which neither bought nor sold anything.
    /// </summary>
    /// <param name="pureGoldCost">
    /// What the drawer already holds a unit of this at, times the surplus - <c>null</c> going out,
    /// where <see cref="Relieve"/> takes the cost from the average a moment later, and <c>null</c>
    /// coming in where there is no average to enter at.
    /// </param>
    /// <remarks>
    /// <para><b>It fetched nothing, and that is a fact rather than a missing rate.</b> Two grams found
    /// in a drawer were sold to nobody, and two grams missing were not either. Saying so is what lets
    /// <see cref="Relieve"/> book a shortage as the loss it is - the metal is gone and the
    /// has it cost went with it. Left unsaid, as it was, a shop could lose a gram a month and no figure
    /// anywhere would move.</para>
    ///
    /// <para><b>No rate, and none is wanted.</b> Both halves are already in fine gold: what the drawer
    /// holds a gram at, and what it therefore gave up. A count taken while the feed is down is still a
    /// count, and pricing one in money would be inventing a sale that never happened.</para>
    ///
    /// <para><b>A surplus is a correction, not a windfall.</b> It enters at the average, so the average
    /// does not move: a count changes how many there are, never what one cost. Entering it at nothing
    /// instead would book found metal as profit - and let a shop manufacture a good month by recording
    /// badly, which is the one door this whole model exists to close.</para>
    ///
    /// <para><b>A surplus of something the shop holds none of has no average, and says so.</b> Two
    /// ceyrek found in a drawer the books call empty cost <i>something</i>, and nothing here knows
    /// what - so the cost is null, the position counts the arrival as unsealed, and every figure for
    /// that valuable is withheld until somebody declares one with <c>ResetVaultCostBasis</c>. The
    /// count itself is never refused over it: a sheet that cannot be closed leaves the drawer holding
    /// what nobody counted, which is worse than a drawer whose cost is openly unknown. This is why
    /// <c>VaultPosting</c> exempts a count from <c>VaultErrors.ArrivalNotCosted</c>.</para>
    /// </remarks>
    public void Adjust(decimal? pureGoldCost)
    {
        PureGoldValue = 0m;
        CostBasisPureGold = pureGoldCost;
    }

    /// <summary>
    /// Records what the drawer gave up for this movement on the way out, and what it therefore earned.
    /// </summary>
    /// <param name="relieved">
    /// What <c>VaultPositionMath.Apply</c> took out of the position for it, and whether the average
    /// behind it covers everything the drawer holds. <c>null</c> only where nothing was relieved.
    /// </param>
    /// <remarks>
    /// <para>Separate from <see cref="Stamp"/> because the two halves are known at different moments:
    /// the rate before the position is touched, the relieved cost only after. Folding them into one
    /// call would mean passing a figure that does not exist yet.</para>
    ///
    /// <para>The profit is <c>fetched − relieved</c>, the mirror of the incoming rule. A payout of
    /// lira that came in when gold was dearer earns what the rate did while the shop held it; one
    /// made after gold rose books the loss, and a drawer that only ever recorded the good direction
    /// would be reporting half a position.</para>
    ///
    /// <para><b>The basis is recorded even where the profit is withheld</b>, and the two used to be
    /// one decision. An average that does not cover the whole holding still says what this movement
    /// took out of the position — the position was moved by exactly that figure — so it belongs on
    /// the row, or a reversal has nothing to put back and the shop's basis drifts once per voided
    /// fiş. What such an average cannot support is a <i>claim</i>, so the kâr goes unanswered on
    /// <c>RelievedCost.CoversEverythingHeld</c> — the same condition
    /// <c>VaultPositionMath.CarryingUnitCost</c> refuses on, so the fiş and the ledger row agree.</para>
    /// </remarks>
    public void Relieve(RelievedCost? relieved)
    {
        CostBasisPureGold = relieved?.PureGoldGrams;
        RealizedProfitPureGold =
            relieved is { CoversEverythingHeld: true } cost && PureGoldValue is { } value
                ? value - cost.PureGoldGrams
                : null;
    }

    /// <summary>
    /// Money to grams of fine gold.
    /// </summary>
    /// <remarks>
    /// Public because <c>VaultPosting</c> converts the shop's standard value with it before handing
    /// the seal back. Two roundings of the same kind of figure, done two ways, is how a drawer's cost
    /// basis comes to disagree with the movement that set it — so this defers to
    /// <see cref="ValuationMath.FineGramsOf"/> rather than repeating its arithmetic. Callers guard the
    /// rate before reaching here; <see cref="ValuationMath.FineGramsOf"/> throws if one forgets.
    /// </remarks>
    public static decimal InPureGold(decimal amount, decimal pureGoldRate) =>
        ValuationMath.FineGramsOf(amount, pureGoldRate);

    /// <summary>This movement as <c>VaultPositionMath</c> reads it.</summary>
    /// <remarks>
    /// One conversion, used by the drawer as it writes and by the replay as it rebuilds. Spelled out
    /// in both places instead, the two would eventually disagree about which columns matter — and the
    /// guarantee that a rebuild reproduces the live row rests on them reading the same movement.
    /// </remarks>
    public PositionEntry ToPositionEntry() =>
        new(Id, OccurredAt, MovementType, SourceKind, Quantity, CostBasisPureGold);

    /// <summary>
    /// The type's own direction, falling back to <paramref name="direction"/> for the one type that
    /// has none.
    /// </summary>
    /// <remarks>
    /// Neither way is the safe guess for a count difference: one direction writes off metal that is
    /// physically there, the other invents metal that is not. So the caller is made to say.
    /// </remarks>
    private static int SignOf(VaultMovementType movementType, VaultDirection? direction) =>
        movementType.NaturalSign()
        ?? (int?)direction
        ?? throw new ArgumentNullException(
            nameof(direction),
            $"A {movementType} movement goes either way — it needs an explicit direction."
        );
}
