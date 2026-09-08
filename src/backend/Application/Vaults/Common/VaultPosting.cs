using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Puts a movement into a drawer: stamps what it was worth in fine gold, finds or opens the balance
/// row it belongs to, applies it, and queues both for the same <c>SaveChanges</c>.
/// </summary>
/// <remarks>
/// <para>The single writer, so that a movement and the quantity it moved are always one fact. A
/// drawer balance that survives without the movement explaining it is exactly what the ledger
/// promises cannot happen, and it only takes one caller forgetting the second half.</para>
///
/// <para><b>The has seal lives here for the same reason, and it is the stronger case.</b> A balance
/// can be recomputed from the movements; a rate cannot be recovered at all. If the stamp sat beside
/// each caller instead, the day one of them forgot it would be a permanent hole in the drawer's cost
/// basis, discovered months later by a report that quietly understates. Here there is one place, and
/// a new movement type inherits it without anyone deciding to.</para>
///
/// <para><b>Already-tracked rows come first.</b> One fiş can carry two lira tenders, and a second
/// database lookup would return a fresh untracked row for a balance this unit of work has already
/// changed — EF would then insert a duplicate against the unique index, or apply only the last
/// movement. <c>Local</c> is what keeps a multi-line document adding up.</para>
///
/// <para>A service rather than a static helper because it now needs a rate. Scoped, alongside the
/// <see cref="IApplicationDbContext"/> it writes through.</para>
/// </remarks>
internal sealed class VaultPosting(IApplicationDbContext context, IExchangeRateService exchangeRates)
{
    /// <summary>
    /// Has gram rates already resolved on this unit of work, by the money they are quoted in.
    /// </summary>
    /// <remarks>
    /// <c>IExchangeRateService</c> caches its snapshot for a few seconds, so the saving is small — but
    /// a ten-line fiş asking ten times still reads oddly in a trace, and a drawer's movements are
    /// overwhelmingly in one currency. Null values are cached too: a feed that had nothing to say a
    /// moment ago will not have changed its mind inside one transaction.
    /// </remarks>
    private readonly Dictionary<DisplayCurrency, decimal?> _rates = [];

    /// <summary>
    /// The tenant-level positions this unit of work has touched.
    /// </summary>
    /// <remarks>
    /// The same reason <c>VaultBalances.Local</c> is consulted before the database below: one fiş can
    /// carry two lira lines, and a second lookup would hand back a fresh untracked row for a position
    /// this unit of work has already advanced.
    /// </remarks>
    private readonly Dictionary<ValuableRef, VaultAssetPosition> _positions = [];

    /// <summary>
    /// What each valuable was held at when this unit of work first asked.
    /// </summary>
    /// <remarks>
    /// <b>A fiş is one moment, and this is what makes that true rather than merely intended.</b> Its
    /// lines already share one sealed has rate; they share one carrying average for the same reason.
    /// Answering afresh after the fiş had posted a line would measure its second payout against a
    /// position its first payout had already moved, and the two lines would report gains from
    /// different moments of the same transaction.
    /// </remarks>
    private readonly Dictionary<ValuableRef, decimal?> _carrying = [];

    /// <returns>
    /// <see cref="VaultErrors.InsufficientQuantity"/> when the drawer does not hold enough to take
    /// the movement out. A state conflict, not a validation failure: the request was well formed and
    /// would have worked a minute ago.
    /// </returns>
    /// <param name="basis">
    /// How to value this movement — see <see cref="MovementBasis"/>. Required rather than defaulted:
    /// the seal cannot be recovered afterwards, and a caller that has a book value or an original to
    /// carry has to say so at the moment it knows. <c>MovementBasis.Market</c> is the ordinary answer
    /// and says out loud that today's rate is meant.
    /// </param>
    /// <summary>
    /// What one unit of <paramref name="asset"/> is held at, in grams of fine gold.
    /// </summary>
    /// <returns>
    /// <c>null</c> when the drawer cannot account for the whole holding — something arrived with no
    /// figure on it, or the position disagrees with the balances. The caller leaves its line uncosted;
    /// zero would report the metal as acquired for free and turn its whole value into profit.
    /// </returns>
    /// <remarks>
    /// <b>Asked of the writer, deliberately.</b> The figure a fiş measures a payout against and the
    /// figure the movement is relieved at have to be the same one — and here they are the same read,
    /// because this caches the row and <see cref="ApplyAsync"/> advances that same row. Asking a
    /// separate reader would be two answers again, which is the whole thing this design removes.
    /// </remarks>
    public async Task<decimal?> CarryingUnitCostAsync(ValuableRef asset, CancellationToken cancellationToken)
    {
        if (_carrying.TryGetValue(asset, out var cached))
            return cached;

        var position = await PositionAsync(asset, cancellationToken);
        var held = await LedgerQuantityAsync(asset, cancellationToken);

        var unit = VaultPositionMath.CarryingUnitCost(position.Snapshot, held);
        _carrying[asset] = unit;

        return unit;
    }

    /// <summary>
    /// The tenant's live position for one valuable, held for the rest of this unit of work.
    /// </summary>
    /// <remarks>
    /// The lookup itself is <see cref="VaultPositions.ForAsync"/>, shared with the command that
    /// declares an anchor. The dictionary is this class's own: one fiş asks for the same valuable
    /// on the tender and again on the payout.
    /// </remarks>
    private async Task<VaultAssetPosition> PositionAsync(ValuableRef asset, CancellationToken cancellationToken)
    {
        if (_positions.TryGetValue(asset, out var tracked))
            return tracked;

        var position = await VaultPositions.ForAsync(context, asset, cancellationToken);
        _positions[asset] = position;
        return position;
    }

    /// <summary>
    /// What the drawers actually hold of one valuable, summed across every one of them.
    /// </summary>
    /// <remarks>
    /// The position is checked against this rather than trusted over it — <c>VaultBalance</c> is the
    /// authority on what is in a çekmece, and a cost that covers less than the metal present is not a
    /// rough average but a figure about nothing.
    /// </remarks>
    private async Task<decimal> LedgerQuantityAsync(ValuableRef asset, CancellationToken cancellationToken) =>
        await context
            .VaultBalances.AsNoTracking()
            .Where(b =>
                b.Kind == asset.Kind
                && b.Currency == asset.Currency
                && b.Purity == asset.Purity
                && b.GoldCoinId == asset.GoldCoinId
            )
            .SumAsync(b => b.Quantity, cancellationToken);

    public async Task<Result> ApplyAsync(
        VaultMovement movement,
        MovementBasis basis,
        CancellationToken cancellationToken
    )
    {
        var asset = movement.Asset;

        // A count neither bought nor sold: both its halves are already in has, so it needs no rate and
        // asks for none. See VaultMovement.Adjust for why a surplus enters at the average rather than
        // at nothing.
        if (movement.MovementType == VaultMovementType.CountAdjustment)
        {
            movement.Adjust(
                movement.Quantity > 0m
                    ? await CarryingUnitCostAsync(asset, cancellationToken) * movement.Quantity
                    : null
            );
        }
        else
        {
            movement.Stamp(basis.Carried ?? await SealAsync(movement, basis.StandardAmount, cancellationToken));
        }

        // Nothing enters this drawer uncosted.
        //
        // One arrival the drawer cannot cost makes CarryingUnitCost refuse for that valuable forever:
        // every later payout books no profit, the position screen prints a dash, and nothing rewrites a
        // movement after the fact. The damage is permanent and out of all proportion to the input.
        //
        // So the rule lives here rather than at the six call sites - one place, and a seventh writer
        // inherits it without anyone deciding to. The commonest cause is a rate the feed could not
        // supply inside its freshness window; refusing the movement turns a bad minute at the counter
        // into a bad minute, instead of a cost basis that can never answer again. How tolerant that is
        // belongs to MaxRateAgeMinutes, not to a figure invented here.
        //
        // Departures are untouched and must stay so: they relieve at an average already in has and need
        // no rate, which this module settled once already. A transfer is exempt because
        // VaultPositionMath skips both its legs - it moves metal between the shop's own drawers and
        // changes no cost. A carried seal is exempt because reversing an unstamped movement leaves the
        // reversal unstamped, and refusing that would make a legacy fis impossible to cancel.
        if (
            movement.Quantity > 0m
            && movement.CostBasisPureGold is null
            && basis.Carried is null
            && movement.MovementType
                is not (VaultMovementType.TransferIn or VaultMovementType.TransferOut)
        )
            return Result.Failure(VaultErrors.ArrivalNotCosted);

        var balance =
            context.VaultBalances.Local.FirstOrDefault(b => b.VaultId == movement.VaultId && b.Asset == asset)
            ?? await context.VaultBalances.FirstOrDefaultAsync(
                b =>
                    b.VaultId == movement.VaultId
                    && b.Kind == asset.Kind
                    && b.Currency == asset.Currency
                    && b.Purity == asset.Purity
                    && b.GoldCoinId == asset.GoldCoinId,
                cancellationToken
            );

        if (balance is null)
        {
            balance = VaultBalance.Open(movement.VaultId, asset);
            context.VaultBalances.Add(balance);
        }

        if (!balance.TryApply(movement))
            return Result.Failure(VaultErrors.InsufficientQuantity);

        // The shop's cost, advanced by the very function the replay folds — see
        // VaultPositionMath.Apply. A transfer falls through it untouched, and that decision lives
        // there rather than here so the drawer and the rebuild cannot disagree about what counts.
        // After TryApply, never before: a movement the drawer refuses must leave no trace.
        var position = await PositionAsync(asset, cancellationToken);
        var step = VaultPositionMath.Apply(position.Snapshot, movement.ToPositionEntry());
        position.Set(step.Position);

        // Only the outgoing half learns anything here: what it was relieved at, and so what it earned.
        // A carried seal already holds both — it is undoing a movement that worked them out — and
        // recomputing would round a second time and leave a milligram behind per voided fiş.
        if (movement.Quantity < 0m && basis.Carried is null)
            movement.Relieve(step.RelievedPureGold);

        context.VaultMovements.Add(movement);
        return Result.Success();
    }

    /// <summary>
    /// Today's seal for a movement: the has gram rate, and what the movement cost in fine gold.
    /// </summary>
    /// <remarks>
    /// <para>The cost is left <c>null</c> unless the caller supplied a book value, and
    /// <see cref="VaultMovement.Stamp"/> then falls back to what was paid — the ordinary case, and the
    /// whole of it for cash. Only a line the shop valued for itself arrives with a figure of its own,
    /// and it is converted here with the movement's own rounding so the two can never disagree.</para>
    ///
    /// <para>No rate means no seal at all: a movement priced in sterling gets none, because the
    /// pricing engine carries no pair for it and a rate invented for the occasion would be worse than
    /// the gap it filled.</para>
    /// </remarks>
    private async Task<MovementSeal> SealAsync(
        VaultMovement movement,
        decimal? standardAmount,
        CancellationToken cancellationToken
    )
    {
        if (await RateForAsync(movement.ValuationCurrency, cancellationToken) is not { } rate || rate <= 0m)
            return default;

        return new MovementSeal(
            rate,
            standardAmount is { } standard ? VaultMovement.InPureGold(standard, rate) : null
        );
    }

    /// <summary>
    /// The price of a gram of fine gold in <paramref name="valuationCurrency"/>, or <c>null</c> when
    /// there is nothing to value or nothing to value it with.
    /// </summary>
    /// <remarks>
    /// A movement priced in sterling gets no stamp: <c>ToDisplayCurrency</c> returns null because the
    /// pricing engine carries no pair for it, and a rate invented for the occasion would be worse than
    /// the gap it filled.
    /// </remarks>
    private async Task<decimal?> RateForAsync(SettlementUnit? valuationCurrency, CancellationToken cancellationToken)
    {
        if (valuationCurrency?.ToDisplayCurrency() is not { } currency)
            return null;

        if (_rates.TryGetValue(currency, out var cached))
            return cached;

        var rate = (
            await exchangeRates.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, currency, cancellationToken)
        )?.Price;

        _rates[currency] = rate;
        return rate;
    }
}
