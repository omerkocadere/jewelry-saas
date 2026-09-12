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
/// <para><b>Nothing is rounded on the way through, with one deliberate exception.</b> Rounding each
/// step and then summing is how a ledger ends up short by a tenth of a gram — the same rule
/// <c>PureMetal</c> states. What a departure is relieved of is the exception, because that figure
/// does not stay in memory: it is stamped onto the movement, at three decimals, and a reversal reads
/// it back to put it where it was. See <see cref="Apply"/>.</para>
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
    /// <remarks>
    /// <para><b>The fold of <see cref="Apply"/>, and nothing else.</b> The drawer advances its live
    /// position with that same function as each movement is written; this rebuilds the position from
    /// the ledger. Two implementations of one rule would eventually disagree, and the disagreement
    /// would be a cost basis nobody could explain.</para>
    ///
    /// <para><b>A cancelled document is not filtered here any more, and does not need to be.</b> The
    /// filter existed because a reversal put metal back with no record of the average it had left at,
    /// so the drawer balanced while the average drifted once per voided fiş. A reversal now carries the
    /// original's relieved cost on its seal — see <c>MovementBasis.CarriedFrom</c> — and puts back
    /// exactly what was taken, which leaves nothing for a filter to undo.</para>
    /// </remarks>
    public static VaultPosition Replay(VaultPosition opening, IEnumerable<PositionEntry> entries) =>
        entries
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .Aggregate(opening, (position, entry) => Apply(position, entry).Position);

    /// <summary>
    /// Applies one movement to a position: the step the drawer takes as it writes, and the replay takes
    /// as it rebuilds.
    /// </summary>
    /// <remarks>
    /// <para><b>Coming in</b> the movement brings its own cost — which is not always what was paid; see
    /// <c>VaultMovement.CostBasisPureGold</c>. There is nothing to relieve, and a movement carrying no
    /// figure leaves the position incomplete, because what it cost is genuinely unknown. Counted rather
    /// than treated as zero: zero would read as metal acquired for nothing and turn into invented
    /// profit the moment it left.</para>
    ///
    /// <para><b>Going out</b> nothing acquires a cost by leaving: it is relieved at the average the
    /// drawer already holds, and the average itself does not move — selling half your gold does not
    /// change what the rest cost. <b>No rate is needed for this half</b>, because the average is
    /// already in has. A movement written during a feed outage still knows what it took out; only what
    /// it fetched is unknown, and only its profit goes unanswered. Counting it as unsealed — which is
    /// what this used to do — left every later sale of that valuable uncosted over a figure the drawer
    /// had all along.</para>
    ///
    /// <para><b>A transfer between the shop's own drawers is not trade.</b> It changes where metal
    /// sits, not what the shop owns or what it paid, and counting it would let a jeweler book a profit
    /// by carrying gold from the depo to the counter. This is why the position is held per tenant
    /// rather than per drawer; see <see cref="VaultCostBasis"/>.</para>
    ///
    /// <para>Only one figure is rounded here — what a departure is relieved of, because that one is
    /// stamped onto the movement and read back by a reversal. Everything else is carried at full
    /// precision; rounding each step and then summing is how a ledger ends up short by a tenth of a
    /// gram.</para>
    /// </remarks>
    public static PositionStep Apply(VaultPosition position, PositionEntry entry)
    {
        // Asked of where the movement came from rather than of two of the ten type values, because a
        // transfer has three legs and only two of them are spelled TransferIn/TransferOut. A refused
        // one returns to the source as a Reversal — deliberately, so the day's incoming total does
        // not credit a drawer with receiving what it sent — and that spelling made the return leg the
        // one leg this skip missed: it added the whole transfer's quantity and cost to a position the
        // outgoing leg had left untouched, out of nothing. What makes a transfer neutral is that it
        // is a transfer.
        if (entry.SourceKind is VaultSourceKind.VaultTransfer)
            return new PositionStep(position, null);

        // An undo has no direction of its own — only the mirror of the movement it undoes — so it
        // cannot be read off the sign the way everything else here is.
        if (entry.MovementType is VaultMovementType.Reversal)
            return Undo(position, entry);

        if (entry.Quantity >= 0m)
        {
            var arrived = position with { Quantity = position.Quantity + entry.Quantity };

            return new PositionStep(
                entry.CostBasisPureGold is { } basis
                    ? arrived with
                    {
                        PureGoldCost = position.PureGoldCost + basis,
                    }
                    : arrived with
                    {
                        UnsealedMovementCount = position.UnsealedMovementCount + 1,
                    },
                null
            );
        }

        var leaving = -entry.Quantity;

        // Rounded here, once, and the position is moved by the very figure the movement will carry.
        //
        // This is the module's one rounding on the way through, and it is not optional: the result is
        // stamped into VaultMovement.CostBasisPureGold, a decimal(12,3), and a reversal reads that
        // column back to put the cost where it was. Left unrounded, SQL Server rounded it on the way
        // in by its own rule while the position kept the full figure — so the shop's basis drifted
        // from the sum of the fişler that moved it, and a voided fiş put back a different number than
        // it took. The same product is rounded the same way on the fiş, by SaleProfitMath.HeldAt, so
        // the two figures for one event agree to the digit.
        var relieved = ValuationMath.RoundFineGrams(position.UnitCostPureGold * leaving);

        return new PositionStep(
            position with
            {
                Quantity = position.Quantity - leaving,
                PureGoldCost = position.PureGoldCost - relieved,
            },
            // What the drawer gave up is always known — the average is already in has — so it is
            // always recorded, and that is what lets a reversal put back exactly what was taken.
            //
            // Whether it can be *reported* is the separate question this flag answers. With an
            // unpriced arrival in the position the average covers less than the metal, so the profit
            // measured against it is a figure about nothing: ₺30.000 counted out of such a drawer
            // read +0,405 Has on the movement and 0,000 on the fiş that produced it. Two answers to
            // one question, and the second "kâr" a jeweler could never reconcile with the day's.
            // VaultMovement.Relieve withholds the profit on this flag and records the basis either
            // way — the withholding belongs to the claim, never to the arithmetic.
            //
            // The position above relieves regardless, because the average has to stay stable while it
            // is wrong: relieving nothing would raise it as the drawer drained, and an average that
            // climbs while metal leaves is worse than one that is merely understated.
            new RelievedCost(relieved, CoversEverythingHeld: position.UnsealedMovementCount == 0)
        );
    }

    /// <summary>
    /// Applies a reversal: the exact negative of the movement it undoes.
    /// </summary>
    /// <remarks>
    /// <para><b>One branch for both directions.</b> An undo is not a movement in its own right, and
    /// its seal already carries what the original moved the cost by — what an arrival was priced at,
    /// or what a departure was relieved of; see <c>MovementBasis.CarriedFrom</c>. Putting that figure
    /// back is the whole rule.</para>
    ///
    /// <para><b>Why the ordinary departure rule is wrong here.</b> Relieving an undo at today's
    /// average puts back a different number than was taken: the quantity lands exactly and the cost
    /// does not, so a shop's average drifts once per voided fiş with nothing on any screen to show
    /// it. Measured on a cancelled ₺1.000 tender: 0,010 has, about ₺70, in whichever direction the
    /// rate had moved since the money came in.</para>
    ///
    /// <para><b>An absent seal is possible on one side only, and it is the side that has to clear a
    /// mark.</b> Undoing an arrival that was never priced removes the reason the position could not
    /// answer for itself; left counted, the drawer stays incomplete forever and
    /// <see cref="CarryingUnitCost"/> refuses every later sale of that valuable over a movement that
    /// no longer exists. A reversal never adds a mark of its own — what it undoes is what set one.</para>
    /// </remarks>
    private static PositionStep Undo(VaultPosition position, PositionEntry entry)
    {
        var carried = entry.CostBasisPureGold ?? 0m;
        var putsBack = entry.Quantity >= 0m;

        return new PositionStep(
            position with
            {
                Quantity = position.Quantity + entry.Quantity,
                PureGoldCost = putsBack ? position.PureGoldCost + carried : position.PureGoldCost - carried,
                UnsealedMovementCount =
                    !putsBack && entry.CostBasisPureGold is null
                        ? Math.Max(0, position.UnsealedMovementCount - 1)
                        : position.UnsealedMovementCount,
            },
            // Undoing an arrival takes its cost back out, and the carried figure is exactly what
            // went in. Nothing carried means nothing was ever added, so nothing is relieved.
            putsBack || entry.CostBasisPureGold is not { } taken
                ? null
                : new RelievedCost(taken, CoversEverythingHeld: true)
        );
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

            return conversions.GetValueOrDefault(cash) is { } factor
                ? ValuationMath.RoundFineGrams(quantity * factor / goldRate)
                : null;
        }

        if (PureMetal.GoldOf(asset, quantity, coins) is var gold and > 0m)
            return ValuationMath.RoundFineGrams(gold);

        // Silver is real metal on a different scale, and only its own gram rate brings it onto this
        // one. Without that rate the row keeps its quantity and loses its valuation.
        var silver = PureMetal.SilverOf(asset, quantity);

        if (silver <= 0m)
            return 0m;

        return silverGramRate is { } silverRate and > 0m
            ? ValuationMath.RoundFineGrams(silver * silverRate / goldRate)
            : null;
    }
}

/// <summary>One movement, reduced to what a replay needs of it.</summary>
/// <param name="Quantity">Signed, as the drawer records it: positive means the drawer holds more.</param>
/// <param name="CostBasisPureGold">
/// What it cost coming in, and — on a <see cref="VaultMovementType.Reversal"/> — the figure to put
/// back. Ignored on an ordinary departure, which is relieved at the average the position already
/// holds.
/// </param>
/// <remarks>
/// Exactly what the replay reads, and nothing else. What a movement fetched going out is not on it:
/// the gain is asked of the step, which knows what the drawer was relieved of, so carrying the figure
/// here would be a second answer to a question <see cref="VaultPositionMath.Apply"/> already answers.
/// </remarks>
public readonly record struct PositionEntry(
    int Id,
    DateTimeOffset OccurredAt,
    VaultMovementType MovementType,
    VaultSourceKind SourceKind,
    decimal Quantity,
    decimal? CostBasisPureGold
);

/// <summary>A position after one movement, and what that movement took out of it.</summary>
/// <param name="Relieved">
/// What an outgoing movement was relieved at. <c>null</c> on anything coming in, and on a transfer,
/// which relieves nothing.
///
/// <para><b>Returned rather than left for the caller to re-derive.</b> The movement stamps it and a
/// reversal puts it back verbatim; a caller multiplying the average out again would round separately,
/// and the two would drift a milligram per voided fiş.</para>
/// </param>
public readonly record struct PositionStep(VaultPosition Position, RelievedCost? Relieved);

/// <summary>What a position gave up for one outgoing movement, and whether it can be quoted.</summary>
/// <param name="PureGoldGrams">
/// Grams of fine gold, already rounded to the module's three decimals by
/// <see cref="VaultPositionMath.Apply"/> — the same figure the position was moved by, so a reversal
/// reading it back off the movement restores the position exactly.
/// </param>
/// <param name="CoversEverythingHeld">
/// Whether the average behind <paramref name="PureGoldGrams"/> accounts for every gram the drawer
/// holds. False while an unpriced arrival stands: the figure is still the right one to relieve, and
/// it is the wrong one to publish a profit from — see <c>VaultMovement.Relieve</c> and
/// <see cref="VaultPositionMath.CarryingUnitCost"/>, which refuses the same position for the same
/// reason.
/// </param>
public readonly record struct RelievedCost(decimal PureGoldGrams, bool CoversEverythingHeld);

/// <summary>Where one valuable stands: how much the shop holds, and what it cost.</summary>
/// <param name="UnsealedMovementCount">
/// Movements that <b>arrived</b> carrying no fine-gold figure. A missing rate is one cause and not
/// the only one — a movement written before that column existed has a rate and no basis — so neither
/// this count nor the message beside it names a cause. Counted rather than treated as zero: zero
/// would read as metal acquired for nothing and turn into invented profit the moment it left. A
/// caller reporting any figure here must report this count beside it.
///
/// <para><b>Only the incoming half can raise it.</b> Metal leaving is relieved at an average that is
/// already in has, so a payout written during a feed outage still knows what it took; only what it
/// fetched goes unanswered, and that is the movement's own profit rather than this position's
/// integrity.</para>
/// </param>
/// <remarks>
/// <b>What has been earned is deliberately not here.</b> Profit belongs to the movement that earned
/// it — <c>VaultMovement.RealizedProfitPureGold</c> — where it can be summed in SQL, attributed to a
/// fiş, and read on the row a jeweler is looking at. An accumulator here would be a second answer to
/// a question the ledger already answers.
/// </remarks>
public readonly record struct VaultPosition(decimal Quantity, decimal PureGoldCost, int UnsealedMovementCount)
{
    /// <summary>Nothing held, nothing paid.</summary>
    public static VaultPosition Empty => default;

    /// <summary>What one unit is held at. Zero when the drawer is empty — there is nothing to average.</summary>
    public decimal UnitCostPureGold => Quantity <= 0m ? 0m : PureGoldCost / Quantity;
}
