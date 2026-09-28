using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// A foreign note priced through the counter's engine: the side of the market it trades on, the
/// shop's own spread on top, and only ever the requesting shop's spread.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CashValuationTests(SqlServerFixture fixture)
{
    private const int Us = 1;
    private const int TheOtherShop = 2;
    private const decimal Bid = 41.10m;
    private const decimal Ask = 41.30m;

    private static readonly IReadOnlyDictionary<CurrencyCode, (decimal Bid, decimal Ask)> Market =
        new Dictionary<CurrencyCode, (decimal Bid, decimal Ask)>
        {
            [CurrencyCode.USD_TRY] = (Bid, Ask),
            [CurrencyCode.EUR_USD] = (1.08m, 1.09m),
        };

    [RequiresDockerFact]
    public async Task ADollarIsTakenInAtTheBid_AndHandedOutAtTheAsk_EachWithTheShopsMargin()
    {
        await SeedAsync();

        Assert.Equal(40.90m, await DollarInLiraAsync(FakeCurrentUser.OnTenant(Us), ValuationSide.Buy));
        Assert.Equal(41.45m, await DollarInLiraAsync(FakeCurrentUser.OnTenant(Us), ValuationSide.Sell));
    }

    [RequiresDockerFact]
    public async Task EachShopQuotesItsOwnSpread_AndNoOneElses()
    {
        await SeedAsync();

        Assert.Equal(40.10m, await DollarInLiraAsync(FakeCurrentUser.OnTenant(TheOtherShop), ValuationSide.Buy));
        Assert.Equal(42.30m, await DollarInLiraAsync(FakeCurrentUser.OnTenant(TheOtherShop), ValuationSide.Sell));
    }

    /// <summary>
    /// The spread is the shop's trade against lira. A dollar priced in euros is a conversion, and a
    /// conversion stays at the ask on both sides as it always did.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACrossBetweenTwoForeignNotes_StillConvertsAtTheAsk()
    {
        await SeedAsync();
        var user = FakeCurrentUser.OnTenant(Us);
        var expected = ValuationMath.RoundUnitPrice(1 / 1.09m);

        Assert.Equal(expected, await DollarAsync(user, ValuationSide.Buy, DisplayCurrency.EUR));
        Assert.Equal(expected, await DollarAsync(user, ValuationSide.Sell, DisplayCurrency.EUR));
    }

    private Task<decimal?> DollarInLiraAsync(ICurrentUser user, ValuationSide side) =>
        DollarAsync(user, side, DisplayCurrency.TRY);

    private async Task<decimal?> DollarAsync(ICurrentUser user, ValuationSide side, DisplayCurrency quoteIn)
    {
        await using var db = fixture.CreateContext(user);

        var valuation = new ValuationService(
            new TenantRateSheet(db, user, TimeProvider.System),
            new StubExchangeRateService(gramRate: 7_000m, pairs: Market),
            StubGoldCoinCatalog.Empty
        );

        var quote = await valuation.ValueAsync(
            ValuableRef.Cash(SettlementUnit.USD),
            quantity: 1m,
            side,
            quoteIn,
            CancellationToken.None
        );

        return quote.Value.UnitPrice;
    }

    private async Task SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantCurrencyRates.IgnoreQueryFilters()
            .Where(rate => rate.TenantId == Us || rate.TenantId == TheOtherShop)
            .ExecuteDeleteAsync(CancellationToken.None);

        db.TenantCurrencyRates.AddRange(
            new TenantCurrencyRate
            {
                TenantId = Us,
                Currency = SettlementUnit.USD,
                BuyMargin = 0.20m,
                SellMargin = 0.15m,
            },
            new TenantCurrencyRate
            {
                TenantId = TheOtherShop,
                Currency = SettlementUnit.USD,
                BuyMargin = 1.00m,
                SellMargin = 1.00m,
            }
        );

        await db.SaveChangesAsync(CancellationToken.None);
    }
}
