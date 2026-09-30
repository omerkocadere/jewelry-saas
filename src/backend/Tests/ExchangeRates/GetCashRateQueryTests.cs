using KuyumSmart.Application.ExchangeRates.GetCashRate;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>The settings page previews a note's kur from the same market side the counter trades on.</summary>
public class GetCashRateQueryTests
{
    [Fact]
    public async Task ANote_ComesWithTheMarketsBidAndAsk()
    {
        var rates = new StubExchangeRateService(
            gramRate: null,
            pairs: new Dictionary<CurrencyCode, (decimal, decimal)> { [CurrencyCode.USD_TRY] = (48.961m, 49.041m) }
        );

        var result = await new GetCashRateQueryHandler(rates).Handle(
            new GetCashRateQuery(SettlementUnit.USD),
            CancellationToken.None
        );

        Assert.Equal((48.961m, 49.041m), (result.Value.Bid, result.Value.Ask));
    }

    [Fact]
    public async Task WithNoMarket_TheKurIsEmpty()
    {
        // An empty (not null) pairs map: StubExchangeRateService throws NotSupportedException when
        // pairs is null at all — this test wants "the pair is quoted by nobody", which is
        // PairSnapshot.Unavailable, not "this double was never wired for pair queries".
        var result = await new GetCashRateQueryHandler(
            new StubExchangeRateService(gramRate: null, pairs: new Dictionary<CurrencyCode, (decimal, decimal)>())
        ).Handle(new GetCashRateQuery(SettlementUnit.EUR), CancellationToken.None);

        Assert.Equal((null, null), (result.Value.Bid, result.Value.Ask));
    }

    [Theory]
    [InlineData(SettlementUnit.TRY)]
    [InlineData(SettlementUnit.PureGoldGram)]
    public void OnlyAForeignNote_IsAsked(SettlementUnit unit)
    {
        var validation = new GetCashRateQueryValidator(new FakeLocalizer()).Validate(new GetCashRateQuery(unit));

        Assert.False(validation.IsValid);
    }
}
