using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>The has gram rate a write will be sealed at, and where it came from.</summary>
public readonly record struct ResolvedPureGoldRate(decimal Price, PureGoldRateSource Source);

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
/// <para>Scoped to the request: the declaration and the cache both belong to one unit of work.</para>
/// </remarks>
internal sealed class PureGoldRates(IExchangeRateService exchangeRates)
{
    private readonly Dictionary<DisplayCurrency, decimal> _declared = [];
    private readonly Dictionary<DisplayCurrency, decimal?> _feed = [];

    /// <summary>
    /// Declares the figure to use in the feed's silence. The handler that owns the unit of work calls
    /// this before it writes anything.
    /// </summary>
    /// <remarks>
    /// Per currency, because a rate is a fact about one: a dollar tender inside a ₺ fiş wants the
    /// dollar's own has rate, and that is a different number.
    /// </remarks>
    public void Declare(DisplayCurrency currency, decimal rate) => _declared[currency] = rate;

    /// <summary>
    /// The rate this write is sealed at, or <c>null</c> when neither the feed nor a person could
    /// answer.
    /// </summary>
    public async Task<ResolvedPureGoldRate?> ForAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        if (!_feed.TryGetValue(currency, out var fed))
        {
            fed = (
                await exchangeRates.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, currency, cancellationToken)
            )?.Price;

            // Null is cached too: a feed that had nothing to say a moment ago will not have changed
            // its mind inside one unit of work.
            _feed[currency] = fed;
        }

        if (fed is { } price and > 0m)
            return new ResolvedPureGoldRate(price, PureGoldRateSource.Feed);

        return _declared.TryGetValue(currency, out var declared) && declared > 0m
            ? new ResolvedPureGoldRate(declared, PureGoldRateSource.Entered)
            : null;
    }
}
