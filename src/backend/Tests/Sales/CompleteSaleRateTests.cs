using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// The rate a fiş is sealed at: the market's, whatever the shop says its stock is worth that day.
/// </summary>
/// <remarks>
/// <para>The ring: 14 ayar, 2,00 gr, 272 milyem işçilik, no margin. <c>(0,272 + 0,585) × 2,00 = 1,714</c> has,
/// which at the feed's ₺7.000 is a label of exactly <b>₺11.998</b>.</para>
///
/// <para>Through the real handler against a real server, because the shop's has fiyatı is a row and the
/// seal is a column: the question is which of the two rates reaches the document that gets written.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CompleteSaleRateTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private const decimal FeedHasAltin = 7_000m;
    private const decimal RingHas = 1.714m;
    private const decimal RingLabel = 11_998m;

    private static readonly DateTimeOffset RungAt = new(2026, 10, 3, 10, 8, 0, TimeSpan.Zero);

    /// <param name="OwnerId">A real account: the sold piece records who sold it, through a foreign key.</param>
    private sealed record Shop(int KasaId, int RingId, int OwnerId);

    [RequiresDockerFact]
    public async Task OnADayTheShopSetItsOwnHasFiyati_AFisIsStillSealedAtTheMarket()
    {
        var shop = await SeedAsync(netWeight: 2.00m, workmanship: 0.272m);

        // Above the market on purpose. Sealed at this, the ring would cost 1,714 × 7.200 = ₺12.340,80 and
        // its own label — priced off the feed — would read as a sale at a loss.
        await SetShopRateAsync(7_200m);

        try
        {
            var feed = new StubExchangeRateService(gramRate: FeedHasAltin, silverGramRate: 60m);

            // No AcceptLoss: a piece sold at its label is not a loss to confirm.
            var result = await CompleteAsync(shop, _ => feed, RingLabel);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

            var fis = await ReadAsync(result.Value);

            Assert.Equal(FeedHasAltin, fis.PureGoldRate);
            Assert.Equal(PureGoldRateSource.Feed, fis.PureGoldRateSource);

            // The money counts at the rate the label was priced from, so a piece sold at its label with
            // no margin earns exactly nothing — not the gap between two rates.
            Assert.Equal(RingHas, Assert.Single(fis.Tenders).FineValue);
            Assert.Equal(0m, Assert.Single(fis.Profits).Amount);
        }
        finally
        {
            await SetShopRateAsync(null);
            await ClearAsync();
        }
    }

    /// <summary>Rings the ring up for cash at <paramref name="price"/>, as its owner, through the real handler.</summary>
    /// <param name="ratesOn">
    /// The request's rate service, built over the request's own context. A stub ignores the context; the
    /// real service reads through it.
    /// </param>
    private async Task<Result<int>> CompleteAsync(
        Shop shop,
        Func<ApplicationDbContext, IExchangeRateService> ratesOn,
        decimal price
    )
    {
        var user = new FakeCurrentUser { UserId = shop.OwnerId };
        await using var db = fixture.CreateContext(user);

        var (handler, command) = Fis(db, user, shop, ratesOn(db), price);

        return await handler.Handle(command, CancellationToken.None);
    }

    /// <summary>The ring sold for cash at <paramref name="price"/>, and the handler that rings it up.</summary>
    /// <remarks>
    /// One rate sheet and one <see cref="FineGramRates"/> between the handler's collaborators, the way one
    /// request's scope hands them out — and the real <see cref="ValuationService"/>, so every rate the fiş
    /// reads goes through the one <paramref name="exchangeRates"/>.
    /// </remarks>
    private static (CompleteSaleDocumentCommandHandler Handler, CompleteSaleDocumentCommand Command) Fis(
        ApplicationDbContext db,
        FakeCurrentUser user,
        Shop shop,
        IExchangeRateService exchangeRates,
        decimal price
    )
    {
        var sheet = RateSheets.Fresh(db, user);
        var catalog = StubGoldCoinCatalog.Empty;
        var rates = new FineGramRates(exchangeRates);

        var handler = new CompleteSaleDocumentCommandHandler(
            db,
            user,
            new ValuationService(sheet, exchangeRates, catalog),
            catalog,
            exchangeRates,
            new VaultPosting(db),
            rates,
            new Valuer(sheet, catalog, rates),
            new FixedTimeProvider(RungAt),
            NullLogger<CompleteSaleDocumentCommandHandler>.Instance
        );

        var command = new CompleteSaleDocumentCommand(
            shop.KasaId,
            CustomerId: null,
            DisplayCurrency.TRY,
            CurrentAccountUnit: null,
            OccurredAt: RungAt,
            Notes: null,
            Items: [new SaleItemInput(shop.RingId, null, null, null, null, 1m, PriceBasis.PerUnit, price, null)],
            Tenders:
            [
                new SaleTenderInput(
                    TenderKind.Cash,
                    SettlementUnit.TRY,
                    Purity: null,
                    GoldCoinId: null,
                    Quantity: price,
                    PriceBasis.PerUnit,
                    Price: 1m,
                    Card: null,
                    SettlementVaultId: null,
                    Description: null
                ),
            ]
        );

        return (handler, command);
    }

    private async Task<SaleDocument> ReadAsync(int documentId)
    {
        await using var db = fixture.CreateContext();

        return await db.SaleDocuments.AsNoTracking().Include(d => d.Tenders).SingleAsync(d => d.Id == documentId);
    }

    /// <summary>This shop's has altın fiyatı in lira for today, or none. Replaced, not added to.</summary>
    private async Task SetShopRateAsync(decimal? gramPrice)
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantFineRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Tenant && r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.TRY)
            .ExecuteDeleteAsync(CancellationToken.None);

        if (gramPrice is { } price)
        {
            db.TenantFineRates.Add(
                new TenantFineRate
                {
                    TenantId = Tenant,
                    Metal = FineMetal.Gold,
                    Currency = DisplayCurrency.TRY,
                    GramPrice = price,
                    // A figure counts only on the day it is for — see TenantFineRate.Day.
                    Day = TimeProvider.System.GetShopToday(),
                }
            );
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>One store, one drawer, one 14-ayar ring on its shelf, and an account to sell it.</summary>
    private async Task<Shop> SeedAsync(decimal netWeight, decimal workmanship)
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var owner = await CounterSeller.EnsureAsync(db);

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        var category = new Category { Code = "YZK", Name = "Yüzük" };
        db.Stores.Add(store);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var kasa = Vault.OpenDrawer("Kasa", store.Id);
        kasa.TenantId = Tenant;
        db.Vaults.Add(kasa);

        var ring = new Product
        {
            TenantId = Tenant,
            StoreId = store.Id,
            CategoryId = category.Id,
            Code = "YZK-0001",
            State = ProductState.Active,
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = workmanship,
        };
        db.Products.Add(ring);
        await db.SaveChangesAsync();

        return new Shop(kasa.Id, ring.Id, owner.UserId!.Value);
    }

    /// <summary>
    /// What this class writes that holds a drawer or a piece in place — before the test and after it.
    /// </summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.SaleDocumentCounters.ExecuteDeleteAsync();
    }
}
