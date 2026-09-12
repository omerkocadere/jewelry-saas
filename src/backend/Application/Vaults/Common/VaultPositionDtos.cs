using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// What the shop holds, what it cost, and what it is worth today — every figure in grams of fine gold.
/// </summary>
/// <remarks>
/// <para><b>Has, not lira, and that is what makes the figures readable.</b> Metal held in has does not
/// change value when the gold price moves — 1,521 g of fine gold is 1,521 g whatever a gram costs
/// today. Cash does: 120.000 ₺ was 17,391 has when it came in and is 15,789 has once gold rises to
/// 7.600, and the shop lost that difference by holding money instead of metal. Stating both on one
/// scale is the only way that comparison can be made at all.</para>
///
/// <para><b>Per tenant, never per drawer.</b> See <c>VaultCostBasis</c>: moving metal between the
/// shop's own drawers is not trade, and a per-drawer cost would book profit on it.</para>
///
/// <para>No localized text travels here — a row carries its valuable as the same four columns the
/// ledger uses, and the client names it.</para>
/// </remarks>
public sealed record VaultPositionDto(
    DisplayCurrency Currency,
    decimal? PureGoldRate,
    IReadOnlyList<VaultPositionRowDto> Rows,
    VaultPositionTotalsDto Totals
);

/// <summary>One valuable's position.</summary>
/// <param name="Quantity">
/// What the drawers actually hold, summed from <c>VaultBalance</c> — the ledger's own answer, not the
/// replay's. The replay is checked against it rather than trusted over it.
/// </param>
/// <param name="MarketPureGold">
/// What it would be worth today, with no margin of the shop's own in it. For metal that is simply its
/// fine content, which is why a rising gold price moves no metal row. <c>null</c> when nothing could
/// value it — a currency the feed carries no pair for.
/// </param>
/// <param name="AnchoredAt">
/// When the current anchor was declared, so the screen can say how recently a cost was last
/// re-based. Re-basing every few weeks means the figures are being managed rather than measured,
/// and the one moment worth saying so is while somebody is about to do it again.
/// </param>
/// <param name="IsAnchored">
/// Whether a cost has ever been declared for this valuable. Without one the replay starts from
/// nothing and understates what the shop paid, so the figures are shown as incomplete rather than as
/// a bargain.
/// </param>
/// <param name="ReconcilesWithLedger">
/// Whether replaying the movements reproduced <paramref name="Quantity"/>. False means something is
/// wrong that no figure here can be trusted through — a backdated movement, or a bug. The screen says
/// so instead of printing a plausible number nobody can check.
/// </param>
/// <param name="UnitCostPureGold">
/// What one unit is held at. <c>null</c> when there is nothing to average, or nothing worth averaging.
///
/// <para><b>Filled by the query, not derived here, and that is the whole point.</b>
/// <paramref name="PureGoldCost"/> is published at the module's three fine-gram decimals, which is
/// right for a figure that is read and wrong for one that is divided again: 92.000 ₺ declared at
/// 7.000 a gram is 13,142857… has, and 13,143 ÷ 92.000 inverts to an entry rate of 6.999,92. The
/// query divides the replay's own unrounded figure instead.</para>
///
/// <para>Gated on <see cref="IsComplete"/> for the same reason
/// <see cref="UnrealizedPureGold"/> is: a cost covering part of the holding divided by all of it is
/// not a rough average, it is a number about nothing. A drawer holding 92.000 ₺ of which only 42.000
/// had ever been costed reported 15.333 ₺/g while gold stood at 7.000.</para>
/// </param>
public sealed record VaultPositionRowDto(
    string AssetKey,
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity,
    decimal PureGoldCost,
    decimal? MarketPureGold,
    int UnsealedMovementCount,
    bool IsAnchored,
    DateTimeOffset? AnchoredAt,
    bool ReconcilesWithLedger,
    decimal? UnitCostPureGold
)
{
    /// <summary>
    /// What is still to be earned on what is held. <c>null</c> when it cannot be answered.
    /// </summary>
    /// <remarks>
    /// <para><b>Gated on <see cref="IsComplete"/>, not only on having a rate.</b> Subtracting a cost
    /// nobody declared from today's value does not produce a smaller gain — it produces the whole
    /// holding as gain. Twenty grams of scrap that has never been costed reported "+18,320 has" in
    /// green, which is the screen saying the shop was given its gold for nothing, and the warning
    /// under it lost that argument every time. Null is the honest answer, and the reader is told
    /// which of the three reasons applies.</para>
    /// </remarks>
    public decimal? UnrealizedPureGold =>
        IsComplete && MarketPureGold is { } market ? market - PureGoldCost : null;

    /// <summary>
    /// Whether every figure on this row can be read at face value.
    /// </summary>
    /// <remarks>
    /// <para>Stated once here rather than reassembled in the template: two separate reasons make a row
    /// unreliable and a screen that checked one of them would be wrong in a way nobody notices.</para>
    ///
    /// <para><b><see cref="IsAnchored"/> is deliberately not one of them.</b> It used to be, and it hid
    /// the answer on exactly the rows that had one: scrap taken in on a fiş, whose whole quantity
    /// arrived through movements the fiş had already costed, printed a dash under "bugün satsan"
    /// beside a stated cost — the screen naming a cost and then saying it had none. The two conditions
    /// that remain already cover what the anchor was guarding against. Metal that predates the
    /// movement history leaves the replay short of the ledger, which is
    /// <see cref="ReconcilesWithLedger"/>; metal that arrived with no figure on it is
    /// <see cref="UnsealedMovementCount"/>. Pass both and every gram held came in through a costed
    /// movement, anchor or no anchor — there is nothing left for one to declare.</para>
    ///
    /// <para>An anchor still matters for what it does: it re-bases a cost and banks the difference as
    /// realised. It is simply not evidence, and requiring it as evidence withheld a figure the row
    /// could prove.</para>
    /// </remarks>
    public bool IsComplete => ReconcilesWithLedger && UnsealedMovementCount == 0;
}

/// <summary>The position as one line.</summary>
/// <param name="UnanchoredAssetCount">
/// Valuables whose cost has never been re-based by hand. <b>Not a fault and not a gap</b> — one that
/// arrived entirely through costed movements is complete without an anchor. Carried so the screen can
/// offer to set one, never to withhold a figure.
/// </param>
/// <param name="UnreconciledAssetCount">
/// Valuables whose replay did not reproduce the drawer's own balance. Any figure above is suspect
/// while this is not zero.
/// </param>
public sealed record VaultPositionTotalsDto(
    decimal PureGoldCost,
    decimal? MarketPureGold,
    int UnsealedMovementCount,
    int UnanchoredAssetCount,
    int UnreconciledAssetCount
)
{
    /// <summary>Whether every figure in this line can be read at face value.</summary>
    /// <remarks>
    /// <see cref="UnanchoredAssetCount"/> is not a term, for the reason
    /// <see cref="VaultPositionRowDto.IsComplete"/> gives at length: an unanchored valuable whose
    /// movements reconcile and are all costed is complete. It stays on the record because the screen
    /// still names which rows have never been re-based.
    /// </remarks>
    public bool IsComplete => UnreconciledAssetCount == 0 && UnsealedMovementCount == 0;

    /// <summary>
    /// What the holding is worth today against what it was taken in at — <b>a valuation, not a gain.</b>
    /// </summary>
    /// <remarks>
    /// <para><b>The shop's earnings are not on this screen and must not be named here.</b> A movement
    /// books what it earned and a fiş sums its own; this says what is held and what it stands at. The
    /// two were both called kâr once, computed different ways, and the jeweler was left to work out
    /// which of them answered the question they had asked.</para>
    ///
    /// <para><c>null</c> while any row below is unreadable — see
    /// <see cref="VaultPositionRowDto.UnrealizedPureGold"/>. A total assembled from rows that cannot
    /// be trusted is the same lie, only harder to trace.</para>
    /// </remarks>
    public decimal? UnrealizedPureGold =>
        IsComplete && MarketPureGold is { } market ? market - PureGoldCost : null;
}
