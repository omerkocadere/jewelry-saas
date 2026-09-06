using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// What one valuable cost the shop, replayed from an anchor and the movements after it.
/// </summary>
/// <remarks>
/// <para><b>Weighted average, not FIFO.</b> Gold is fungible and gets melted together, so a lot
/// identity does not survive the crucible and FIFO would track something that stops existing. The
/// average is also the figure a jeweler can hold in their head — "47 grams, at 7.000" — and check.
/// Every movement is stamped, so FIFO stays computable later if the shop ever wants it; the choice
/// is not a one-way door.</para>
///
/// <para><b>Pure arithmetic, no database.</b> The mirror of <c>SaleProfit</c>: the rule lives here and
/// is tested here, and the handler only feeds it rows.</para>
///
/// <para><b>Nothing is rounded on the way through.</b> Rounding each step and then summing is how a
/// ledger ends up short by a tenth of a gram — the same rule <c>PureMetal</c> states. Callers round
/// at the storage or display edge.</para>
/// </remarks>
public static class VaultPositionMath
{
    /// <summary>
    /// Applies <paramref name="entries"/> to <paramref name="opening"/> and returns where the valuable
    /// stands.
    /// </summary>
    /// <param name="opening">
    /// The declared anchor, or <see cref="VaultPosition.Empty"/> when the shop has never set one — in
    /// which case the replay starts from nothing and the caller says so, because a position replayed
    /// over an incomplete history understates what the shop holds.
    /// </param>
    /// <param name="entries">
    /// Every movement of this one valuable after the anchor. Order does not matter: this sorts, so a
    /// caller cannot get the average wrong by forgetting an <c>OrderBy</c>.
    /// </param>
    public static VaultPosition Replay(VaultPosition opening, IEnumerable<PositionEntry> entries)
    {
        var rows = entries.ToList();
        var cancelled = CancelledSources(rows);

        var quantity = opening.Quantity;
        var cost = opening.PureGoldCost;
        var realized = opening.RealizedPureGold;
        var unsealed = opening.UnsealedMovementCount;

        foreach (var entry in rows.OrderBy(e => e.OccurredAt).ThenBy(e => e.Id))
        {
            if (Skips(entry, cancelled))
                continue;

            if (entry.Quantity > 0m)
            {
                // Coming in. What it cost is what the drawer gave up for it — which is not always what
                // it paid; see VaultMovement.CostBasisPureGold.
                quantity += entry.Quantity;

                if (entry.CostBasisPureGold is { } basis)
                    cost += basis;
                else
                    unsealed++;
            }
            else
            {
                // Going out. Nothing acquires a cost by leaving: it is relieved at the average the
                // drawer already holds, and whatever it fetched above that is earned. The average
                // itself does not move — selling half your gold does not change what the rest cost.
                var leaving = -entry.Quantity;
                var average = quantity <= 0m ? 0m : cost / quantity;
                var relieved = average * leaving;

                if (entry.PureGoldValue is { } fetched)
                    realized += fetched - relieved;
                else
                    unsealed++;

                quantity -= leaving;
                cost -= relieved;
            }
        }

        return new VaultPosition(quantity, cost, realized, unsealed);
    }

    /// <summary>
    /// What one unit of a valuable is held at, in grams of fine gold — or <c>null</c> when the replay
    /// cannot answer for everything the drawer holds.
    /// </summary>
    /// <param name="replayed">The position <see cref="Replay"/> produced for this valuable.</param>
    /// <param name="ledgerQuantity">
    /// What the drawers actually hold, summed from <c>VaultBalance</c>. The replay is checked against
    /// it rather than trusted over it — the same rule <c>VaultPositionRowDto.IsComplete</c> states.
    /// </param>
    /// <remarks>
    /// <para><b>Null is not zero, and the difference is the whole point.</b> Zero says the metal was
    /// acquired for nothing, which turns its entire value into profit the moment it leaves. Null says
    /// the shop does not know, and a line costed from null is left out of every profit figure and
    /// counted in <c>SaleDocument.UncostedLineCount</c>.</para>
    ///
    /// <para><b>Not rounded.</b> A lira is held at 0,0001398 has and three decimals would report it as
    /// free. The caller multiplies by a quantity first and rounds the product, which is the only
    /// rounding the figure should ever see.</para>
    ///
    /// <para><b>Metal leaving does not move this.</b> <see cref="Replay"/> relieves an outgoing
    /// movement at the average and leaves the average where it was, so every outgoing line of one fiş
    /// may be costed against the figure that stood when the fiş opened, in any order. That is what
    /// lets a sale read this once instead of re-reading it per line.</para>
    /// </remarks>
    public static decimal? CarryingUnitCost(VaultPosition replayed, decimal ledgerQuantity)
    {
        if (replayed.UnsealedMovementCount > 0)
            return null;

        // The replay must account for everything held. Metal that predates the ledger cost something
        // nobody recorded, and averaging the part that is known over the whole would quote a price the
        // shop never paid.
        if (replayed.Quantity != ledgerQuantity || ledgerQuantity <= 0m)
            return null;

        return replayed.PureGoldCost / ledgerQuantity;
    }

    /// <summary>
    /// What a holding is worth today in fine gold, with none of the shop's own margin in it.
    /// </summary>
    /// <remarks>
    /// <para><b>Deliberately not <see cref="IValuationService"/>.</b> That applies the tenant's buying
    /// or selling rate, and either one would put the shop's own unearned margin into a figure meant to
    /// say what it is holding. A position is measured at the market, not at the counter.</para>
    ///
    /// <para><b>Metal needs no rate at all.</b> Its worth in has is its fine content, so a gold row
    /// does not move when gold does — which is right, and the reason the cash rows are the ones that
    /// show an exchange loss.</para>
    /// </remarks>
    public static decimal? MarketValueInPureGold(
        ValuableRef asset,
        decimal quantity,
        decimal? goldGramRate,
        decimal? silverGramRate,
        IReadOnlyDictionary<DisplayCurrency, decimal?> conversions,
        IReadOnlyDictionary<int, GoldCoin> coins
    )
    {
        if (goldGramRate is not { } goldRate || goldRate <= 0m)
            return null;

        if (asset.Kind is ValuableKind.Cash)
        {
            // Foreign notes cross to the shop's own money first. A currency the feed carries no pair
            // for gets no figure rather than a guessed one.
            if (asset.Currency?.ToDisplayCurrency() is not { } cash)
                return null;

            return conversions.GetValueOrDefault(cash) is { } factor ? Round(quantity * factor / goldRate) : null;
        }

        if (PureMetal.GoldOf(asset, quantity, coins) is var gold and > 0m)
            return Round(gold);

        // Silver is real metal on a different scale, and only its own gram rate brings it onto this
        // one. Without that rate the row keeps its quantity and loses its valuation.
        var silver = PureMetal.SilverOf(asset, quantity);

        if (silver <= 0m)
            return 0m;

        return silverGramRate is { } silverRate and > 0m ? Round(silver * silverRate / goldRate) : null;
    }

    /// <summary>
    /// The module's fine-gram precision, applied once at the edge.
    /// </summary>
    /// <remarks>
    /// Public because a position's cost and realised figures are rounded by the handler that reports
    /// them, and a second spelling of "three decimals, away from zero" beside this one is how the two
    /// halves of a row come to disagree about the same gram.
    /// </remarks>
    public static decimal Round(decimal value) => Math.Round(value, 3, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The documents whose movements were undone, so both halves can be dropped together.
    /// </summary>
    /// <remarks>
    /// <para><b>A cancelled fiş contributed nothing, so it must leave nothing behind</b> — no
    /// quantity, no cost, and above all no realised profit. Replaying its two halves in sequence
    /// cannot achieve that: the sale relieves metal at the average of that moment, and the reversal
    /// puts it back with no record of what that average was. The drawer would balance while the
    /// average quietly drifted, once per voided fiş.</para>
    ///
    /// <para>Pairing them individually is not possible — <c>SourceId</c> names the document, not the
    /// movement it reverses — and it is also unnecessary. Cancellation is all-or-nothing
    /// (<c>CancelSaleDocumentCommand</c> reverses every movement a document wrote), so the presence of
    /// one <see cref="VaultMovementType.Reversal"/> condemns the whole group, and dropping the group
    /// leaves quantity and cost exactly where they were before the document existed.</para>
    ///
    /// <para>Movements typed in by hand carry no <c>SourceId</c> and cannot be reversed this way, so
    /// they are never caught by it.</para>
    /// </remarks>
    private static HashSet<(VaultSourceKind, int)> CancelledSources(List<PositionEntry> rows) =>
        [
            .. rows
                .Where(e => e.MovementType is VaultMovementType.Reversal && e.SourceId is not null)
                .Select(e => (e.SourceKind, e.SourceId!.Value)),
        ];

    /// <remarks>
    /// <b>A transfer between the shop's own drawers is not trade.</b> It changes where metal sits, not
    /// what the shop owns or what it paid — and counting it would let a jeweler book a profit by
    /// carrying gold from the depo to the counter. This is why the basis is held per tenant rather
    /// than per drawer; see <see cref="VaultCostBasis"/>.
    /// </remarks>
    private static bool Skips(PositionEntry entry, HashSet<(VaultSourceKind, int)> cancelled) =>
        entry.MovementType is VaultMovementType.TransferIn or VaultMovementType.TransferOut
        || (entry.SourceId is { } id && cancelled.Contains((entry.SourceKind, id)));
}

/// <summary>One movement, reduced to what a replay needs of it.</summary>
/// <param name="Quantity">Signed, as the drawer records it: positive means the drawer holds more.</param>
/// <param name="CostBasisPureGold">What it cost coming in. Ignored on the way out.</param>
/// <param name="PureGoldValue">What it fetched going out. Ignored on the way in.</param>
public readonly record struct PositionEntry(
    int Id,
    DateTimeOffset OccurredAt,
    VaultMovementType MovementType,
    VaultSourceKind SourceKind,
    int? SourceId,
    decimal Quantity,
    decimal? CostBasisPureGold,
    decimal? PureGoldValue
);

/// <summary>Where one valuable stands: how much, at what cost, and what has been earned on it.</summary>
/// <param name="RealizedPureGold">
/// Profit already banked on this valuable — what leaving metal fetched above what it was held at,
/// plus whatever declaring a new anchor settled. Distinct from the unrealised gain, which is a
/// question about today's rate and therefore not this type's to answer.
/// </param>
/// <param name="UnsealedMovementCount">
/// Movements that moved quantity but carried no fine-gold figure. A missing rate is one cause and
/// not the only one — a movement written before this column existed has a rate and no basis — so
/// neither this count nor the message beside it names a cause. Counted rather than treated as
/// zero: zero would read as metal acquired for nothing and turn into invented profit the moment it
/// left. A caller reporting any figure here must report this count beside it.
/// </param>
public readonly record struct VaultPosition(
    decimal Quantity,
    decimal PureGoldCost,
    decimal RealizedPureGold,
    int UnsealedMovementCount
)
{
    /// <summary>No anchor, nothing held, nothing earned.</summary>
    public static VaultPosition Empty => default;

    /// <summary>What one unit is held at. Zero when the drawer is empty — there is nothing to average.</summary>
    public decimal UnitCostPureGold => Quantity <= 0m ? 0m : PureGoldCost / Quantity;
}
