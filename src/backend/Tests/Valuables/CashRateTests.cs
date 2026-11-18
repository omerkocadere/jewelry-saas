using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// What a foreign note changes hands at against lira — <see cref="ValuationRates.CashPayableRate"/>.
/// </summary>
public class CashRateTests
{
    private const decimal Bid = 41.10m;
    private const decimal Ask = 41.30m;

    private static readonly TenantCurrencyRate Spread = new()
    {
        Currency = SettlementUnit.USD,
        BuyMargin = 0.20m,
        SellMargin = 0.15m,
    };

    [Fact]
    public void TakingANoteIn_PaysTheBid_LessTheTenantsMargin() =>
        Assert.Equal(40.90m, ValuationRates.CashPayableRate(Bid, Ask, Spread, ValuationSide.Buy));

    [Fact]
    public void HandingANoteOut_ChargesTheAsk_PlusTheTenantsMargin() =>
        Assert.Equal(41.45m, ValuationRates.CashPayableRate(Bid, Ask, Spread, ValuationSide.Sell));

    [Fact]
    public void WithoutATenantRow_TheMarketsOwnSidesApply()
    {
        Assert.Equal(Bid, ValuationRates.CashPayableRate(Bid, Ask, rate: null, ValuationSide.Buy));
        Assert.Equal(Ask, ValuationRates.CashPayableRate(Bid, Ask, rate: null, ValuationSide.Sell));
    }

    [Fact]
    public void AMarginThatEatsTheWholeBid_QuotesNothing_RatherThanZero() =>
        Assert.Null(ValuationRates.CashPayableRate(bid: 0.10m, Ask, Spread, ValuationSide.Buy));
}
