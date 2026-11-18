using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Infrastructure.Services.Caching;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>A tenant's prices for its screens: both sides, from the counter's engine, cached per tenant.</summary>
public class PriceScreenQuotesTests
{
    private const int Tenant = 7;

    private static readonly GoldCoin Ceyrek = new()
    {
        Id = 3,
        Code = GoldCoinCatalog.CeyrekYeni,
        GramWeight = 1.754m,
        Fineness = 0.916m,
        PureGoldGrams = 1.605m,
        IsActive = true,
    };

    private readonly RecordingValuation _valuation = new();
    private readonly RecordingCache _cache = new();
    private readonly TenantRatesVersion _versions = new();

    /// <summary>The screen and the counter price through the same door, so they cannot disagree.</summary>
    [Fact]
    public async Task EveryValuableIsPricedOnBothSides_ForOneUnit_ThroughTheCountersEngine()
    {
        var quotes = await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        var lines = await Catalog().AllAsync(CancellationToken.None);
        var valuables = await ValuablesAsync();
        Assert.Equal(valuables.Count * 2, _valuation.Calls.Count);
        Assert.All(_valuation.Calls, call => Assert.Equal((1m, DisplayCurrency.TRY), (call.Quantity, call.Currency)));

        foreach (var asset in valuables)
        {
            Assert.Contains(_valuation.Calls, call => call.Asset == asset && call.Side == ValuationSide.Buy);
            Assert.Contains(_valuation.Calls, call => call.Asset == asset && call.Side == ValuationSide.Sell);
        }

        Assert.Equal(lines.Select(line => line.AssetKey), quotes.Rows.Select(row => row.AssetKey));
    }

    /// <summary>
    /// A kuyumcu's board heads with has. It is priced by the same engine as every other line, on both sides
    /// and in the board's own currency — the tenant's has milyem × the has rate — never the market's bid/ask.
    /// </summary>
    [Fact]
    public async Task TheHasLine_HeadsTheBoard_PricedOnBothSides_ByTheCountersEngine()
    {
        var quotes = await Quotes().ForAsync(DisplayCurrency.EUR, CancellationToken.None);

        var has = quotes.Rows[0];
        Assert.Equal(
            (
                PriceScreenLines.PureGoldKey,
                PriceScreenLineKind.PureGold,
                RecordingValuation.PureGoldBuy,
                RecordingValuation.PureGoldSell
            ),
            (has.AssetKey, has.Kind, has.Buy, has.Sell)
        );
        Assert.Equal(
            [(ValuationSide.Buy, DisplayCurrency.EUR), (ValuationSide.Sell, DisplayCurrency.EUR)],
            _valuation.PureGoldCalls
        );
    }

    [Fact]
    public async Task EachRow_CarriesItsBuyAndSell_AndACoinItsCode()
    {
        var quotes = await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        var coin = Assert.Single(quotes.Rows, row => row.AssetKey == ValuableRef.Coin(Ceyrek.Id).AssetKey);
        Assert.Equal(
            (RecordingValuation.BuyPrice, RecordingValuation.SellPrice, "CEYREK_YENI"),
            (coin.Buy, coin.Sell, coin.CoinCode)
        );
    }

    [Fact]
    public async Task TheFeedsReadingTime_TravelsWithThePrices()
    {
        var quotes = await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(StubExchangeRateService.QuotedAt, quotes.AsOf);
    }

    /// <summary>
    /// A feed that has gone quiet leaves every row unquoted — and the board still says when its figures
    /// were last true, which is what the TV prints under "ask for today's price".
    /// </summary>
    [Fact]
    public async Task AQuietFeed_StillSaysWhenItLastSpoke()
    {
        var lastSpoke = new DateTimeOffset(2026, 9, 25, 20, 55, 0, TimeSpan.Zero);
        var quotes = await Quotes(new StubExchangeRateService(gramRate: null, lastKnown: 6_900m, asOf: lastSpoke))
            .ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(lastSpoke, quotes.AsOf);
    }

    /// <summary>
    /// Ten TVs of one tenant ask together; the prices are made once per tenant per rate copy, not once per
    /// TV — keyed so plainly that the key itself names the copy and the margin version it came from.
    /// </summary>
    [Fact]
    public async Task ThePricesAreCachedPerTenantCurrencyRateCopyAndMarginVersion()
    {
        await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);
        var callsAfterFirst = _valuation.Calls.Count;
        await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(callsAfterFirst, _valuation.Calls.Count);

        var write = Assert.Single(_cache.Writes);
        Assert.Equal(CacheTags.ForTenant(Tenant, $"price-screen-quotes:TRY:1:{_versions.For(Tenant)}"), write.Key);
        Assert.Equal(PriceScreenQuotes.Lifetime, write.Expiration);
    }

    /// <summary>
    /// The key names the data scope's tenant — the tenant whose margins the prices were counted on, and whose saved
    /// margin moves the version — so two tenants never share a board, and a scope with no tenant has none to read.
    /// </summary>
    [Fact]
    public async Task EachTenantsScope_HasPricesOfItsOwn_AndAScopeWithNoTenant_HasNone()
    {
        const int Other = Tenant + 1;
        _versions.Advance(Other);

        await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);
        await Quotes(scope: DataScope.Tenant(Other)).ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(
            [
                CacheTags.ForTenant(Tenant, $"price-screen-quotes:TRY:1:{_versions.For(Tenant)}"),
                CacheTags.ForTenant(Other, $"price-screen-quotes:TRY:1:{_versions.For(Other)}"),
            ],
            _cache.Writes.Select(write => write.Key)
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Quotes(scope: DataScope.Platform).ForAsync(DisplayCurrency.TRY, CancellationToken.None)
        );
    }

    [Fact]
    public async Task TwoScreensOfOneTenant_ShareOneCount_OfTheSameCopy()
    {
        var quotes = Quotes();

        await quotes.ForAsync(DisplayCurrency.TRY, CancellationToken.None);
        var calls = _valuation.Calls.Count;
        await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(calls, _valuation.Calls.Count);
    }

    [Fact]
    public async Task ANewRateCopy_IsCountedAgain()
    {
        var rates = new StubExchangeRateService(gramRate: 6_700m);
        await Quotes(rates).ForAsync(DisplayCurrency.TRY, CancellationToken.None);
        var calls = _valuation.Calls.Count;

        rates.Stamp++;
        await Quotes(rates).ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(calls * 2, _valuation.Calls.Count);
    }

    [Fact]
    public async Task ASavedMargin_IsCountedAgain()
    {
        var versions = new TenantRatesVersion();
        await Quotes(versions: versions).ForAsync(DisplayCurrency.TRY, CancellationToken.None);
        var calls = _valuation.Calls.Count;

        versions.Advance(Tenant);
        await Quotes(versions: versions).ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(calls * 2, _valuation.Calls.Count);
    }

    /// <summary>Ten TVs woken by one change ask at once; the tenant's board is counted once.</summary>
    [Fact]
    public async Task ManyScreensWokenTogether_AreCountedOnce()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        var hybrid = services.BuildServiceProvider().GetRequiredService<HybridCache>();
        var cache = new HybridCacheService(hybrid);
        var versions = new TenantRatesVersion();

        await Task.WhenAll(
            Enumerable
                .Range(0, 10)
                .Select(_ =>
                    Quotes(cache: cache, versions: versions).ForAsync(DisplayCurrency.TRY, CancellationToken.None)
                )
        );

        Assert.Equal((await ValuablesAsync()).Count * 2, _valuation.Calls.Count);
    }

    private PriceScreenQuotes Quotes(
        StubExchangeRateService? rates = null,
        ICacheService? cache = null,
        TenantRatesVersion? versions = null,
        DataScope? scope = null
    ) =>
        new(
            _valuation,
            Catalog(),
            rates ?? new StubExchangeRateService(gramRate: 7_000m),
            cache ?? _cache,
            TestDataScope.Of(scope ?? DataScope.Tenant(Tenant)),
            versions ?? _versions
        );

    /// <summary>The lines the counter's engine prices — every one but the has line.</summary>
    private static async Task<List<ValuableRef>> ValuablesAsync() =>
        [.. (await Catalog().AllAsync(CancellationToken.None)).Select(line => line.Valuable).OfType<ValuableRef>()];

    private static PriceScreenCatalog Catalog() => new(new PriceBoardCatalog(StubGoldCoinCatalog.Holding(Ceyrek)));

    internal sealed record Call(ValuableRef Asset, decimal Quantity, ValuationSide Side, DisplayCurrency Currency);

    private sealed class RecordingValuation : IValuationService
    {
        public const decimal BuyPrice = 11_100m;
        public const decimal SellPrice = 11_450m;
        public const decimal PureGoldBuy = 6_560m;
        public const decimal PureGoldSell = 6_625m;

        public List<Call> Calls { get; } = [];

        public List<(ValuationSide Side, DisplayCurrency Currency)> PureGoldCalls { get; } = [];

        public Task<decimal?> QuotePureGoldAsync(
            ValuationSide side,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        )
        {
            PureGoldCalls.Add((side, currency));
            return Task.FromResult<decimal?>(side == ValuationSide.Buy ? PureGoldBuy : PureGoldSell);
        }

        public Task<Result<ValuationResult>> ValueAsync(
            ValuableRef asset,
            decimal quantity,
            ValuationSide side,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        )
        {
            Calls.Add(new Call(asset, quantity, side, currency));
            var price = side == ValuationSide.Buy ? BuyPrice : SellPrice;
            return Task.FromResult(Result.Success(new ValuationResult(price, price, 0m, 7_000m)));
        }
    }
}
