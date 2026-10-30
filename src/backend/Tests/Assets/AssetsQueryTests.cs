using KuyumSmart.Application.Assets.Common;
using KuyumSmart.Application.Assets.GetAssets;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Assets;

/// <summary>
/// Varlıklarım counts its shelves in the has a fiş counts them at, and withholds it from whoever may
/// not read what the tenant paid.
/// </summary>
/// <remarks>
/// <para><b>Against a real server, because the shelf half is grouped SQL now.</b> The has spends each
/// piece's own işçilik, so the multiplication moved into the database (<c>StockValuation</c>) and the
/// handler's own grouping — weighed counts, net weights, the incomplete predicate, fixed-cost stock by
/// currency — is new SQL that <c>AssetFoldTests</c> cannot see: that one tests the fold over figures
/// already summed.</para>
///
/// <para><b>And end to end, because the redaction is part of the answer.</b> A pure test over a DTO shows
/// what the gate does; only the handler shows that it is wired in, on the one screen whose headline
/// contains a cost.</para>
///
/// <para>One branch, five pieces: two valued gold, one valued silver, a card whose işçilik nobody typed,
/// and a watch. In the çekmece beside them, twenty grams of 22 ayar hurda and two çeyrek — both at figures
/// <b>this tenant set and the catalog did not</b>, so a drawer valued past the board comes back with a
/// different number and the fixture says which.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class AssetsQueryTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    /// <summary>Two grams of 14K at 272 milyem: <c>(0,272 + 0,585) × 2,00 = 1,714</c>.</summary>
    private const decimal RingHas = 1.714m;

    /// <summary>Ten grams of 22K at 150 milyem: <c>(0,150 + 0,916) × 10,00 = 10,660</c>.</summary>
    private const decimal BraceletHas = 10.660m;

    /// <summary>Forty grams of 925 at 120 milyem: <c>(0,120 + 0,925) × 40,00 = 41,800</c> has gümüş.</summary>
    private const decimal ChainHas = 41.800m;

    /// <summary>This tenant's has milyemi for 22 ayar — the catalog assays it at 916.</summary>
    private const decimal OurScrapFineness = 0.900m;

    /// <summary>This tenant's has çarpanı for a çeyrek — the market settles one at 1,605.</summary>
    private const decimal OurCeyrekHas = 1.610m;

    /// <summary>
    /// Twenty grams of 22 ayar hurda and two çeyrek, at the tenant's own figures:
    /// <c>0,900 × 20 + 1,610 × 2 = 21,220</c>. No labour in any of it.
    /// </summary>
    private const decimal DrawerHas = 21.220m;

    /// <summary>What the same drawer would come back as off the catalog: <c>0,916 × 20 + 1,605 × 2</c>.</summary>
    private const decimal DrawerAtCatalog = 21.530m;

    private static readonly VaultMovementContext Context = new(DateTimeOffset.UnixEpoch, null, "seed");

    private sealed record Seeded(int StoreId, int CounterUserId, GoldCoin Ceyrek, IReadOnlyList<Product> Stock);

    private static Product Card(
        int storeId,
        int categoryId,
        string code,
        MetalType? metal,
        Karat? purity,
        decimal? netWeight,
        decimal? workmanship,
        PricingMode mode = PricingMode.GramBased,
        FixedCostInfo? fixedCost = null
    ) =>
        new()
        {
            TenantId = Tenant,
            StoreId = storeId,
            CategoryId = categoryId,
            Code = code,
            State = ProductState.Active,
            PricingMode = mode,
            MetalType = metal,
            Purity = purity,
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = workmanship,
            FixedCostInfo = fixedCost,
        };

    private async Task<Seeded> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        var rings = new Category { Code = "YUZ", Name = "Yüzük" };
        var watches = new Category { Code = "SAT", Name = "Saat" };
        db.Stores.Add(store);
        db.Categories.AddRange(rings, watches);
        await db.SaveChangesAsync();

        // A real account, assigned to the drawer: a store-bound role reaches a çekmece through VaultUser,
        // so without the assignment a seller's drawer half reads nought and the redaction test would pass
        // over an empty response.
        var counter = await CounterSeller.EnsureAsync(db);

        var vault = Vault.OpenDrawer("Kasa", store.Id);
        vault.TenantId = Tenant;
        vault.AssignedUsers.Add(new VaultUser { UserId = counter.UserId!.Value });
        db.Vaults.Add(vault);
        await db.SaveChangesAsync();

        var ceyrek = await SeedRatesAsync(db);

        var opening = VaultTransaction.Open(vault.Id, VaultSourceKind.Manual, null, DateTimeOffset.UnixEpoch);
        db.VaultTransactions.Add(opening);

        Deposit(db, opening, vault.Id, ValuableRef.Gold(Karat.Karat22), 20m);
        Deposit(db, opening, vault.Id, ValuableRef.Coin(ceyrek.Id), 2m);

        List<Product> stock =
        [
            Card(store.Id, rings.Id, "YUZ-0001", MetalType.Gold, Karat.Karat14, 2.00m, 0.272m),
            Card(store.Id, rings.Id, "YUZ-0002", MetalType.Gold, Karat.Karat22, 10.00m, 0.150m),
            Card(store.Id, rings.Id, "YUZ-0003", MetalType.Silver, Karat.Silver925, 40.00m, 0.120m),
            // The card nobody finished: 14K, weighed, and no işçilik on file — so no has at all.
            Card(store.Id, rings.Id, "YUZ-0004", MetalType.Gold, Karat.Karat14, 3.00m, null),
            Card(
                store.Id,
                watches.Id,
                "SAT-0001",
                null,
                null,
                null,
                null,
                mode: PricingMode.FixedCost,
                fixedCost: new FixedCostInfo(100m, DisplayCurrency.EUR)
            ),
        ];

        db.Products.AddRange(stock);
        await db.SaveChangesAsync();

        return new Seeded(store.Id, counter.UserId.Value, ceyrek, stock);
    }

    /// <summary>One drawer row, opened and credited through the domain's own writer.</summary>
    private static void Deposit(
        ApplicationDbContext db,
        VaultTransaction transaction,
        int vaultId,
        ValuableRef asset,
        decimal quantity
    )
    {
        var movement = VaultMovement.Create(transaction, asset, quantity, VaultMovementType.OpeningBalance, Context);
        var balance = VaultBalance.Open(vaultId, asset);

        Assert.True(balance.TryApply(movement));

        db.VaultMovements.Add(movement);
        db.VaultBalances.Add(balance);
    }

    /// <summary>
    /// This tenant's own 22 ayar has milyemi and its çeyrek çarpanı, replaced rather than added to.
    /// </summary>
    /// <remarks>
    /// Both deliberately differ from the defaults the catalog and the hallmark supply, which is the only
    /// way a test can tell a board reading from a figure reached past it. A coin row of its own each time,
    /// so the unique (TenantId, GoldCoinId) index cannot collide with a neighbour on this container.
    /// </remarks>
    private static async Task<GoldCoin> SeedRatesAsync(ApplicationDbContext db)
    {
        await db.TenantCoinRates.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.TenantGoldRates.IgnoreQueryFilters().Where(rate => rate.Purity == Karat.Karat22).ExecuteDeleteAsync();

        db.TenantGoldRates.Add(
            new TenantGoldRate
            {
                TenantId = Tenant,
                Purity = Karat.Karat22,
                BuyFineness = 0.890m,
                SellFineness = Karat.Karat22.GetFineness(),
                PureFineness = OurScrapFineness,
            }
        );

        var ceyrek = new GoldCoin
        {
            Code = $"CEYREK_{Guid.NewGuid():N}"[..20],
            GramWeight = 1.7540m,
            Fineness = 0.916m,
            PureGoldGrams = 1.605m,
            DisplayOrder = 1,
        };

        db.GoldCoins.Add(ceyrek);
        await db.SaveChangesAsync();

        db.TenantCoinRates.Add(
            new TenantCoinRate
            {
                TenantId = Tenant,
                GoldCoinId = ceyrek.Id,
                PureGoldGrams = OurCeyrekHas,
                BuyPureGoldGrams = 1.585m,
                SellPureGoldGrams = 1.625m,
            }
        );

        await db.SaveChangesAsync();

        return ceyrek;
    }

    private async Task<AssetsDto> ReadAsync(FakeCurrentUser session, GoldCoin ceyrek)
    {
        await using var context = fixture.CreateContext(session);

        // The real Valuer over the real rate rows: the whole question here is whether the tenant's own
        // figures reach the screen, so a stubbed board would test nothing. The feed is silent on gold,
        // which no figure on this screen needs — cash contributes to no metal total here by construction.
        var feed = new StubExchangeRateService(gramRate: null, silverGramRate: 60m);
        var valuer = new Valuer(
            RateSheets.Fresh(context),
            StubGoldCoinCatalog.Holding(ceyrek),
            new FineGramRates(feed)
        );

        var handler = new GetAssetsQueryHandler(context, session, valuer);
        var result = await handler.Handle(new GetAssetsQuery(), CancellationToken.None);

        return result.Value;
    }

    [RequiresDockerFact]
    public async Task TheShelfCountsEachPieceAtWhatAFisWouldCountIt()
    {
        var tenant = await SeedAsync();
        var assets = await ReadAsync(new FakeCurrentUser(), tenant.Ceyrek);

        // Summed from ProductCost itself rather than from a literal: this is the assertion that fails if
        // the screen and the fiş ever stop agreeing. 1,714 + 10,660 = 12,374.
        var byThePiece = tenant.Stock.Sum(p => ProductCost.PureGoldOf(p) ?? 0m);

        Assert.Equal(RingHas + BraceletHas, byThePiece);
        Assert.Equal(byThePiece, assets.Shelf.FineCostGoldGrams);
        Assert.Equal(ChainHas, assets.Shelf.FineCostSilverGrams);
    }

    [RequiresDockerFact]
    public async Task TheHeadlineIsTheDrawerPlusTheShelf()
    {
        var tenant = await SeedAsync();
        var assets = await ReadAsync(new FakeCurrentUser(), tenant.Ceyrek);

        // Two halves added once, and both answer "what would a fiş count this at": the drawer at this
        // tenant's own has milyemi and has çarpanı, the shelf at each piece's (milyem + işçilik).
        Assert.Equal(DrawerHas, assets.Vault.FineGoldGrams);
        Assert.Equal(DrawerHas + RingHas + BraceletHas, assets.FineGoldGrams);
        Assert.Equal(ChainHas, assets.FineSilverGrams);
    }

    [RequiresDockerFact]
    public async Task TheDrawerCountsAtTheTenantsOwnFigures_NotTheCatalogs()
    {
        var tenant = await SeedAsync();
        var assets = await ReadAsync(new FakeCurrentUser(), tenant.Ceyrek);

        // ⭐ The ruling: a tenant whose çeyrek çarpanı is 1,610 reads 1,610 here, as it does on the Kasa
        // card, on a transfer and on a fiş. Standing on the catalog's 1,605 and the hallmark's 916 was
        // the same "two numbers, one label" defect the shelf half was just moved off.
        var coin = Assert.Single(assets.Vault.Rows, r => r.Asset.Kind == ValuableKind.GoldCoin);
        Assert.Equal(2m, coin.Quantity);
        Assert.Equal(OurCeyrekHas * 2m, coin.FineGrams);

        var hurda = Assert.Single(assets.Vault.Rows, r => r.Asset.Kind == ValuableKind.Gold);
        Assert.Equal(OurScrapFineness * 20m, hurda.FineGrams);

        // The rows add up to the total printed over them, and neither is the catalog's answer.
        Assert.Equal(DrawerHas, assets.Vault.Rows.Sum(r => r.FineGrams));
        Assert.Equal(DrawerHas, assets.Vault.FineGoldGrams);
        Assert.NotEqual(DrawerAtCatalog, assets.Vault.FineGoldGrams);
    }

    [RequiresDockerFact]
    public async Task TheCardNobodyFinished_KeepsItsGramsAndIsCountedRatherThanValued()
    {
        var tenant = await SeedAsync();
        var assets = await ReadAsync(new FakeCurrentUser(), tenant.Ceyrek);

        // Its hallmark row still holds it — the tenant owns three grams of 14K whatever is missing from the
        // record — and it contributes not one milligram of has.
        var karat14 = Assert.Single(assets.Shelf.Rows, r => r.Purity == Karat.Karat14);
        Assert.Equal(2, karat14.ProductCount);
        Assert.Equal(5.00m, karat14.NetWeightGrams);
        Assert.Equal(RingHas, karat14.FineCostGrams);

        // Said out loud instead, and never added to anything.
        Assert.Equal(1, assets.Shelf.IncompleteProductCount);

        // The watch is stock rather than a gap, and is counted apart from both.
        Assert.Equal(1, assets.Shelf.Fixed.ProductCount);
        Assert.Equal(100m, Assert.Single(assets.Shelf.Fixed.Cost).Amount);
        Assert.Equal(DisplayCurrency.EUR, Assert.Single(assets.Shelf.Fixed.Cost).Currency);
    }

    [RequiresDockerFact]
    public async Task ASeller_ReadsTheDrawerWholeAndTheShelfWithoutAHas()
    {
        var tenant = await SeedAsync();

        var seller = new FakeCurrentUser
        {
            Role = AppRoles.StoreStaff,
            StoreId = tenant.StoreId,
            UserId = tenant.CounterUserId,
        };
        var assets = await ReadAsync(seller, tenant.Ceyrek);

        // The gate is in the handler, not only in the pure function beside it.
        Assert.Null(assets.Shelf.FineCostGoldGrams);
        Assert.Null(assets.Shelf.FineCostSilverGrams);
        Assert.All(assets.Shelf.Rows, row => Assert.Null(row.FineCostGrams));

        // The headline too — it contains the shelf, and the drawer beside it is visible, so leaving it
        // would hand the hidden half back as one subtraction.
        Assert.Null(assets.FineGoldGrams);
        Assert.Null(assets.FineSilverGrams);
        Assert.Empty(assets.Shelf.Fixed.Cost);

        // What they do read: the drawer at the tenant's own has, and the shelves as counts and grams.
        Assert.Equal(DrawerHas, assets.Vault.FineGoldGrams);

        var karat14 = Assert.Single(assets.Shelf.Rows, r => r.Purity == Karat.Karat14);
        Assert.Equal(2, karat14.ProductCount);
        Assert.Equal(5.00m, karat14.NetWeightGrams);
        Assert.Equal(1, assets.Shelf.IncompleteProductCount);
        Assert.Equal(1, assets.Shelf.Fixed.ProductCount);
    }

    /// <summary>
    /// The handler's own gate admits a stock officer — though nothing on this screen ever asks it to.
    /// </summary>
    /// <remarks>
    /// <para><b>Varlıklarım is TenantAdmin-only, at the endpoint and at the route guard</b>
    /// (<c>Api/Endpoints/Assets.cs</c> → <c>TenantAdminPolicy</c>), and that is the owner's decision
    /// about the screen: "how much does the tenant hold, across its branches" is an owner's question. So a
    /// stock officer does not read the shelf's has here; they never reach the request at all.</para>
    ///
    /// <para><b>What this pins is the second lock, not the first.</b> The response is redacted by
    /// <c>ProductConfidentiality</c> on <c>CanSeeProductCost</c>, which is deliberately wider than the
    /// admins — a stock officer types the işçilik in when they add a piece, so withholding the figure it
    /// produces would hide nothing from them, and that is the same gate the product screens use. The
    /// policy on the endpoint is one edit away from being loosened; this asserts the handler answers by
    /// its own rule when it is, rather than turning into the hole the moment the route opens.</para>
    /// </remarks>
    [RequiresDockerFact]
    public async Task TheCostGateAdmitsAStockOfficer_ThoughTheEndpointNeverLetsOneIn()
    {
        var tenant = await SeedAsync();

        var officer = new FakeCurrentUser
        {
            Role = AppRoles.StockOfficer,
            StoreId = tenant.StoreId,
            UserId = tenant.CounterUserId,
        };
        var assets = await ReadAsync(officer, tenant.Ceyrek);

        Assert.Equal(RingHas + BraceletHas, assets.Shelf.FineCostGoldGrams);
        Assert.Equal(DrawerHas + RingHas + BraceletHas, assets.FineGoldGrams);
    }
}
