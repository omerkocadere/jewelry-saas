using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>The has gram rate a write will be sealed at, where it came from and when it was read.</summary>
/// <param name="AsOf">
/// The quote's own moment, or <c>null</c> for a figure somebody at the counter typed — a typed rate
/// belongs to the person who typed it, and the row already carries who that was.
/// </param>
public readonly record struct ResolvedPureGoldRate(decimal Price, PureGoldRateSource Source, DateTimeOffset? AsOf);

/// <summary>
/// The <b>one</b> owner of the rate a write is sealed at.
/// </summary>
/// <remarks>
/// <para><b>Why one.</b> The fiş read the feed for itself and the drawer read it again for itself.
/// In practice they landed on the same snapshot, but nothing guaranteed it — and "two answers to
/// one question" is the mistake this module keeps making. With a single reading the two figures
/// cannot come apart.</para>
///
/// <para><b>While the feed can speak it is the only authority.</b> A declared figure is used in its
/// silence and nowhere else. The other way round would let somebody at the counter write their own
/// rate over a live one — and every kâr on the document is computed from that number.</para>
///
/// <para><b>Declare everything before reading anything.</b> The first <see cref="ForAsync"/> for a
/// currency settles that currency for the whole unit of work, so a declaration arriving afterwards
/// could not change what was already sealed and would silently do nothing. It throws instead — see
/// <see cref="Declare"/>.</para>
///
/// <para>Scoped to the request: the declaration and the cache both belong to one unit of work.</para>
/// </remarks>
internal sealed class PureGoldRates(IExchangeRateService exchangeRates)
{
    private readonly Dictionary<DisplayCurrency, decimal> _declared = [];
    private readonly Dictionary<DisplayCurrency, MetalRate?> _feed = [];

    /// <summary>
    /// Declares the figure to use in the feed's silence. The handler that owns the unit of work calls
    /// this before it writes anything.
    /// </summary>
    /// <remarks>
    /// <para>Per currency, because a rate is a fact about one: a dollar tender inside a ₺ fiş wants the
    /// dollar's own has rate, and that is a different number.</para>
    ///
    /// <para><b>A declaration after the first read of that currency is a bug, not a late edit.</b> The
    /// figure has already sealed whatever was written with it, and accepting the declaration would
    /// leave a handler believing its rate was in force over rows sealed without it. Loudest failure
    /// wins: a retried transaction that declares inside its own lambda used to declare a second time on
    /// the second attempt, after the first attempt had already read — this is what makes that visible
    /// instead of quietly harmless.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="currency"/> has already been resolved on this unit of work.
    /// </exception>
    public void Declare(DisplayCurrency currency, decimal rate)
    {
        if (_feed.ContainsKey(currency))
            throw new InvalidOperationException(
                $"The has rate for {currency} was already resolved on this unit of work. Declare before reading."
            );

        _declared[currency] = rate;
    }

    /// <summary>
    /// The rate this write is sealed at, or <c>null</c> when neither the feed nor a person could
    /// answer.
    /// </summary>
    public async Task<ResolvedPureGoldRate?> ForAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        if (!_feed.TryGetValue(currency, out var fed))
        {
            fed = await exchangeRates.GetMetalGramRateAsync(
                SettlementUnit.PureGoldGram,
                currency,
                cancellationToken
            );

            // Null is cached too: a feed that had nothing to say a moment ago will not have changed
            // its mind inside one unit of work. It is also what closes the door on a late Declare —
            // the key is present either way.
            _feed[currency] = fed;
        }

        if (fed is { Price: > 0m })
            return new ResolvedPureGoldRate(fed.Price, PureGoldRateSource.Feed, fed.AsOf);

        return _declared.TryGetValue(currency, out var declared) && declared > 0m
            ? new ResolvedPureGoldRate(declared, PureGoldRateSource.Entered, AsOf: null)
            : null;
    }
}
