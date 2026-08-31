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
    public async Task<Result> ApplyAsync(
        VaultMovement movement,
        MovementBasis basis,
        CancellationToken cancellationToken
    )
    {
        movement.Stamp(basis.Carried ?? await SealAsync(movement, basis.StandardAmount, cancellationToken));

        var asset = movement.Asset;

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
