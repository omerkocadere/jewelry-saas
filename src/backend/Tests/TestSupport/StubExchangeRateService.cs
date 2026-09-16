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
internal class StubExchangeRateService(
    decimal? gramRate,
    decimal? lastKnown = null,
    DateTimeOffset? asOf = null,
    decimal? silverGramRate = null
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

    public Task<PairSnapshot> GetPairSnapshotAsync(
        CurrencyCode symbol,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<MetalRatesResult> GetMetalRatesAsync(
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(new MetalRatesResult(Quoted(gramRate), Quoted(silverGramRate)));

    /// <summary>One metal's reading, with the fixed moment every stubbed quote carries.</summary>
    private MetalRate? Quoted(decimal? price) =>
        price is { } value ? new MetalRate(value, Provider.Harem, asOf ?? QuotedAt) : null;

    public Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetConversionRatesAsync(
        DisplayCurrency target,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<Quote?> GetQuoteAsync(CurrencyCode symbol, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
