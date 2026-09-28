using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>A shop's prices for its screens: both sides, from the counter's engine, cached per shop.</summary>
public class PriceScreenQuotesTests
{
    private const int Shop = 7;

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

    /// <summary>The screen and the counter price through the same door, so they cannot disagree.</summary>
    [Fact]
    public async Task EveryAssetIsPricedOnBothSides_ForOneUnit_ThroughTheCountersEngine()
    {
        var quotes = await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        var catalog = await Catalog().AllAsync(CancellationToken.None);
        Assert.Equal(catalog.Count * 2, _valuation.Calls.Count);
        Assert.All(_valuation.Calls, call => Assert.Equal((1m, DisplayCurrency.TRY), (call.Quantity, call.Currency)));

        foreach (var entry in catalog)
        {
            Assert.Contains(_valuation.Calls, call => call.Asset == entry.Asset && call.Side == ValuationSide.Buy);
            Assert.Contains(_valuation.Calls, call => call.Asset == entry.Asset && call.Side == ValuationSide.Sell);
        }

        Assert.Equal(catalog.Select(entry => entry.Asset.AssetKey), quotes.Rows.Select(row => row.AssetKey));
    }

    [Fact]
    public async Task EachRow_CarriesItsBuyAndSell_AndACoinItsCode()
    {
        var quotes = await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        var coin = Assert.Single(quotes.Rows, row => row.AssetKey == ValuableRef.Coin(Ceyrek.Id).AssetKey);
        Assert.Equal((RecordingValuation.BuyPrice, RecordingValuation.SellPrice, "CEYREK_YENI"), (coin.Buy, coin.Sell, coin.CoinCode));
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
    /// Ten TVs in one shop tick every three seconds; the prices are made once per shop per tick, not
    /// once per TV — and never shared with the shop next door.
    /// </summary>
    [Fact]
    public async Task ThePricesAreCachedPerShopAndCurrency_ForSeconds()
    {
        await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);
        var callsAfterFirst = _valuation.Calls.Count;
        await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(callsAfterFirst, _valuation.Calls.Count);

        var write = Assert.Single(_cache.Writes);
        Assert.Equal(CacheTags.ForTenant(Shop, "price-screen-quotes:TRY"), write.Key);
        Assert.Equal(TimeSpan.FromSeconds(3), write.Expiration);
    }

    private PriceScreenQuotes Quotes(StubExchangeRateService? rates = null) =>
        new(_valuation, Catalog(), rates ?? new StubExchangeRateService(gramRate: 7_000m), _cache, FakeCurrentUser.OnTenant(Shop));

    private static PriceBoardCatalog Catalog() => new(StubGoldCoinCatalog.Holding(Ceyrek));

    internal sealed record Call(ValuableRef Asset, decimal Quantity, ValuationSide Side, DisplayCurrency Currency);

    private sealed class RecordingValuation : IValuationService
    {
        public const decimal BuyPrice = 11_100m;
        public const decimal SellPrice = 11_450m;

        public List<Call> Calls { get; } = [];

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
