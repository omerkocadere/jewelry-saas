using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A double that answers the two metals' gram rates and throws the moment anything else is touched.
/// </summary>
/// <remarks>
/// There is no mocking library in this repo, and there should not be: a hand-written double cannot
/// quietly hide which method was really called. The unused members throw
/// <see cref="NotSupportedException"/> so that the day a test starts leaning on one, it says so by
/// breaking.
/// </remarks>
/// <param name="gramRate">The has altın gram rate, or <c>null</c> for a feed with nothing to say.</param>
/// <param name="silverGramRate">
/// The has gümüş gram rate. Defaults to <c>null</c>, which is a silent silver feed — the answer every
/// test that predates a silver fiş expects.
/// </param>
/// <param name="pairs">
/// Bid and ask for the currency pairs a test quotes — <c>USD_TRY</c>, <c>EUR_USD</c>. A pair left out
/// is a silent one. Defaults to <c>null</c>, under which both pair methods throw as they always did.
/// </param>
internal class StubExchangeRateService(
    decimal? gramRate,
    decimal? lastKnown = null,
    DateTimeOffset? asOf = null,
    decimal? silverGramRate = null,
    IReadOnlyDictionary<CurrencyCode, (decimal Bid, decimal Ask)>? pairs = null
) : IExchangeRateService
{
    /// <summary>
    /// The moment a stubbed quote claims to have been read at, when a test does not care which.
    /// </summary>
    /// <remarks>
    /// Fixed rather than <c>UtcNow</c>: a test that asserts a rate's <c>AsOf</c> reached a screen has
    /// to be able to name the value it expects.
    /// </remarks>
    public static readonly DateTimeOffset QuotedAt = new(2026, 9, 16, 11, 32, 0, TimeSpan.Zero);

    /// <summary>The copy a test prices from; move it to make a price board recompute.</summary>
    public long Stamp { get; set; } = 1;

    public Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default) => Task.FromResult(Stamp);

    /// <remarks>
    /// Unused by default like every member a test does not lean on, and virtual like the gram rate: the
    /// tests that are about a lock override the one they need.
    /// </remarks>
    public virtual Task<RateLock> OpenLockAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    /// <inheritdoc cref="OpenLockAsync" path="/remarks" />
    public virtual bool TryPin(Guid lockId) => throw new NotSupportedException();

    public virtual Task<MetalRate?> GetMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Quoted(metalUnit == SettlementUnit.PureSilverGram ? silverGramRate : gramRate));

    public virtual Task<LastKnownMetalRate?> GetLastKnownMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(asOf is { } when && lastKnown is { } price ? new LastKnownMetalRate(price, when) : null);

    public Task<PairSnapshot> GetPairSnapshotAsync(CurrencyCode symbol, CancellationToken cancellationToken = default)
    {
        if (pairs is null)
            throw new NotSupportedException();

        if (Pair(symbol) is not { } rate)
            return Task.FromResult(PairSnapshot.Unavailable(symbol));

        var reading = new ProviderReading(
            Provider.Harem,
            rate,
            RateVerdict.For(rate, baseline: null, maxDeviationPercent: 5)
        );
        return Task.FromResult(new PairSnapshot(symbol, [reading], Provider.Harem));
    }

    public Task<MetalRatesResult> GetMetalRatesAsync(
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(new MetalRatesResult(Quoted(gramRate), Quoted(silverGramRate)));

    /// <summary>One metal's reading, with the fixed moment every stubbed quote carries.</summary>
    private MetalRate? Quoted(decimal? price) =>
        price is { } value ? new MetalRate(value, Provider.Harem, asOf ?? QuotedAt) : null;

    /// <remarks>At the ask, inverted where the pair runs the other way — the real service's rule.</remarks>
    public Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetConversionRatesAsync(
        DisplayCurrency target,
        CancellationToken cancellationToken = default
    )
    {
        if (pairs is null)
            throw new NotSupportedException();

        var factors = Enum.GetValues<DisplayCurrency>()
            .ToDictionary(
                source => source,
                source =>
                {
                    if (source == target)
                        return (decimal?)1m;

                    var (code, invert) = RatePairs.ForCross(source, target);
                    if (Pair(code) is not { } rate)
                        return null;

                    return invert ? 1 / rate.SellingPrice : rate.SellingPrice;
                }
            );

        return Task.FromResult<IReadOnlyDictionary<DisplayCurrency, decimal?>>(factors);
    }

    private ExchangeRate? Pair(CurrencyCode code) =>
        pairs!.TryGetValue(code, out var quote)
            ? new ExchangeRate
            {
                Provider = Provider.Harem,
                CurrencyCode = code,
                BuyingPrice = quote.Bid,
                SellingPrice = quote.Ask,
                QueryDate = asOf ?? QuotedAt,
                RateDate = asOf ?? QuotedAt,
            }
            : null;
}
