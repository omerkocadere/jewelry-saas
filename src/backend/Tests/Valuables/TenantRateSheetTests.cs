using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Infrastructure.Services.Valuation;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Whose milyem is a document measured against — and what the answer is when the request belongs to
/// no shop at all.
/// </summary>
/// <remarks>
/// <para><b>The global tenant filter cannot answer this.</b> It reads
/// <c>CurrentTenantId == null || e.TenantId == CurrentTenantId</c>, so a SuperAdmin request — whose
/// tenant is null — is a bypass and gets every shop's rows. Keyed by hallmark or by coin that is a
/// duplicate-key throw with two shops configured and, with one, a document quietly priced against a
/// stranger's figures. Neither shows up on any screen.</para>
///
/// <para>Against a real server because the question <i>is</i> the query: which rows come back for
/// whom. Nothing in-memory proves how an explicit predicate composes with a global filter that is
/// itself conditional.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TenantRateSheetTests(SqlServerFixture fixture)
{
    private const int Us = 1;
    private const int TheOtherShop = 2;

    /// <summary>The hallmark both shops price — and neither of them counts at.</summary>
    private const Karat Purity = Karat.Karat14;

    private const decimal OurPureFineness = 0.5700m;
    private const decimal TheirPureFineness = 0.5400m;

    /// <summary>What each shop pays for a gram of 14K — the figure <c>ValuationService</c> quotes on.</summary>
    private const decimal OurBuyFineness = 0.5600m;
    private const decimal TheirBuyFineness = 0.5000m;

    private const decimal HasAltinTry = 7_000m;

    [RequiresDockerFact]
    public async Task EachShopReadsItsOwnMilyem_AndOnlyItsOwn()
    {
        await SeedTwoShopsAsync();

        Assert.Equal(OurPureFineness, await PureFinenessAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(TheirPureFineness, await PureFinenessAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
    }

    /// <summary>
    /// <b>No tenant means no rows, never every tenant's.</b> Left to the global filter this read
    /// returned both shops' 14K rows and <c>ToDictionaryAsync</c> threw on the duplicate hallmark —
    /// and with only one other shop configured it would not have thrown at all, it would have priced
    /// the request against that shop's milyem.
    /// </summary>
    [RequiresDockerFact]
    public async Task ARequestBelongingToNoShop_GetsNoRowsRatherThanEveryShops()
    {
        await SeedTwoShopsAsync();

        var platformAdmin = FakeCurrentUser.SuperAdmin();
        await using var db = fixture.CreateContext(platformAdmin);
        var sheet = new TenantRateSheet(db, platformAdmin);

        Assert.Empty(await sheet.ScrapAsync(CancellationToken.None));
        Assert.Empty(await sheet.CoinsAsync(CancellationToken.None));
    }

    /// <summary>
    /// The board is one consumer, and it has to read through the sheet — so a request with no shop
    /// lands on the hallmark rather than on the shop next door's figure.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheBoardMeasuresAgainstTheRequestsOwnShop()
    {
        await SeedTwoShopsAsync();

        Assert.Equal(OurPureFineness, await BoardFinenessAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(TheirPureFineness, await BoardFinenessAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
        Assert.Equal(Purity.GetFineness(), await BoardFinenessAsync(FakeCurrentUser.SuperAdmin()));
    }

    /// <summary>
    /// The POS quote path is the other consumer, and it had the same hole. Scrap prices at
    /// <c>buying milyem × has rate</c>, so the milyem is readable straight off the unit price.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePosQuoteIsPricedOnTheRequestsOwnShop()
    {
        await SeedTwoShopsAsync();

        Assert.Equal(OurBuyFineness * HasAltinTry, await QuotedGramPriceAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(
            TheirBuyFineness * HasAltinTry,
            await QuotedGramPriceAsync(FakeCurrentUser.OnTenant(TheOtherShop))
        );
        Assert.Equal(Purity.GetFineness() * HasAltinTry, await QuotedGramPriceAsync(FakeCurrentUser.SuperAdmin()));
    }

    private async Task<decimal> PureFinenessAsync(ICurrentUser user)
    {
        await using var db = fixture.CreateContext(user);

        return (await new TenantRateSheet(db, user).ScrapAsync(CancellationToken.None))[Purity].PureFineness;
    }

    private async Task<decimal> BoardFinenessAsync(ICurrentUser user)
    {
        await using var db = fixture.CreateContext(user);

        var feed = new StubExchangeRateService(HasAltinTry);
        var valuer = new Valuer(
            new TenantRateSheet(db, user),
            StubGoldCoinCatalog.Empty,
            feed,
            new PureGoldRates(feed)
        );

        return (await valuer.BoardAsync(CancellationToken.None)).ScrapFinenessOf(Purity);
    }

    private async Task<decimal?> QuotedGramPriceAsync(ICurrentUser user)
    {
        await using var db = fixture.CreateContext(user);

        var valuation = new ValuationService(
            new TenantRateSheet(db, user),
            new StubExchangeRateService(HasAltinTry),
            StubGoldCoinCatalog.Empty
        );

        var quote = await valuation.ValueAsync(
            ValuableRef.ScrapGold(Purity),
            quantity: 1m,
            ValuationSide.Buy,
            DisplayCurrency.TRY,
            CancellationToken.None
        );

        return quote.Value.UnitPrice;
    }

    /// <summary>Two shops, each counting and paying for 14K differently.</summary>
    /// <remarks>
    /// <para>Seeded through one context with <c>TenantId</c> stamped by hand. The fixture's tenant
    /// interceptor stamps only rows left at 0, and with the session's own shop — so the second shop's
    /// rows have to say whose they are, and the tenant filter is a read-side rule that does not stop a
    /// write.</para>
    ///
    /// <para>The rows are replaced rather than added to. Every test in this class seeds, the container
    /// is shared across the collection, and <c>(TenantId, Purity)</c> is unique — so the delete has to
    /// ignore the tenant filter, or it clears one shop's row and collides on the other's.</para>
    /// </remarks>
    private async Task SeedTwoShopsAsync()
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantScrapRates.IgnoreQueryFilters()
            .Where(rate => rate.Purity == Purity)
            .ExecuteDeleteAsync(CancellationToken.None);

        db.TenantScrapRates.AddRange(
            Scrap(Us, OurBuyFineness, OurPureFineness),
            Scrap(TheOtherShop, TheirBuyFineness, TheirPureFineness)
        );

        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static TenantScrapRate Scrap(int tenantId, decimal buy, decimal pure) =>
        new()
        {
            TenantId = tenantId,
            Purity = Purity,
            BuyFineness = buy,
            SellFineness = Purity.GetFineness(),
            PureFineness = pure,
        };
}
