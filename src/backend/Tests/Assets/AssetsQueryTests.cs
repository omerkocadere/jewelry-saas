using KuyumSmart.Application.Assets.Common;
using KuyumSmart.Application.Assets.GetAssets;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Assets;

/// <summary>
/// Varlıklarım counts its shelves in the has a fiş counts them at, and withholds it from whoever may
/// not read what the shop paid.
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
/// and a watch. Twenty grams of 22 ayar hurda in the çekmece beside them.</para>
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

    /// <summary>Twenty grams of 22 ayar hurda in the drawer: <c>0,916 × 20 = 18,320</c>. No labour in it.</summary>
    private const decimal DrawerHas = 18.320m;

    private static readonly VaultMovementContext Context = new(DateTimeOffset.UnixEpoch, null, "seed");

    private sealed record Shop(int StoreId, int CounterUserId, IReadOnlyList<Product> Stock);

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

    private async Task<Shop> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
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

        var hurda = ValuableRef.ScrapGold(Karat.Karat22);
        var opening = VaultTransaction.Open(vault.Id, VaultSourceKind.Manual, null, DateTimeOffset.UnixEpoch);
        var movement = VaultMovement.Create(opening, hurda, 20m, VaultMovementType.OpeningBalance, Context);
        var balance = VaultBalance.Open(vault.Id, hurda);
        Assert.True(balance.TryApply(movement));
        db.VaultTransactions.Add(opening);
        db.VaultMovements.Add(movement);
        db.VaultBalances.Add(balance);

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

        return new Shop(store.Id, counter.UserId!.Value, stock);
    }

    private async Task<AssetsDto> ReadAsync(FakeCurrentUser session)
    {
        await using var context = fixture.CreateContext(session);

        var handler = new GetAssetsQueryHandler(context, session, StubGoldCoinCatalog.Empty);
        var result = await handler.Handle(new GetAssetsQuery(), CancellationToken.None);

        return result.Value;
    }

    [RequiresDockerFact]
    public async Task TheShelfCountsEachPieceAtWhatAFisWouldCountIt()
    {
        var shop = await SeedAsync();
        var assets = await ReadAsync(new FakeCurrentUser());

        // Summed from ProductCost itself rather than from a literal: this is the assertion that fails if
        // the screen and the fiş ever stop agreeing. 1,714 + 10,660 = 12,374.
        var byThePiece = shop.Stock.Sum(p => ProductCost.PureGoldOf(p) ?? 0m);

        Assert.Equal(RingHas + BraceletHas, byThePiece);
        Assert.Equal(byThePiece, assets.Shelf.FineCostGoldGrams);
        Assert.Equal(ChainHas, assets.Shelf.FineCostSilverGrams);
    }

    [RequiresDockerFact]
    public async Task TheHeadlineIsTheDrawerPlusTheShelf()
    {
        await SeedAsync();
        var assets = await ReadAsync(new FakeCurrentUser());

        // Two substances added once: the drawer's hurda carries no labour, so its physical metal already
        // is what a fiş counts it at, and the shelf's has spends the shop's işçilik.
        Assert.Equal(DrawerHas, assets.Vault.PureGoldGrams);
        Assert.Equal(DrawerHas + RingHas + BraceletHas, assets.FineGoldGrams);
        Assert.Equal(ChainHas, assets.FineSilverGrams);
    }

    [RequiresDockerFact]
    public async Task TheCardNobodyFinished_KeepsItsGramsAndIsCountedRatherThanValued()
    {
        await SeedAsync();
        var assets = await ReadAsync(new FakeCurrentUser());

        // Its hallmark row still holds it — the shop owns three grams of 14K whatever is missing from the
        // record — and it contributes not one milligram of has.
        var karat14 = Assert.Single(assets.Shelf.Rows, r => r.Purity == Karat.Karat14);
        Assert.Equal(2, karat14.ProductCount);
        Assert.Equal(5.00m, karat14.NetWeightGrams);
        Assert.Equal(RingHas, karat14.FineCostGoldGrams);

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
        var shop = await SeedAsync();

        var seller = new FakeCurrentUser
        {
            Role = AppRoles.StoreStaff,
            StoreId = shop.StoreId,
            UserId = shop.CounterUserId,
        };
        var assets = await ReadAsync(seller);

        // The gate is in the handler, not only in the pure function beside it.
        Assert.Null(assets.Shelf.FineCostGoldGrams);
        Assert.Null(assets.Shelf.FineCostSilverGrams);
        Assert.All(assets.Shelf.Rows, row => Assert.Null(row.FineCostGoldGrams));

        // The headline too — it contains the shelf, and the drawer beside it is visible, so leaving it
        // would hand the hidden half back as one subtraction.
        Assert.Null(assets.FineGoldGrams);
        Assert.Null(assets.FineSilverGrams);
        Assert.Empty(assets.Shelf.Fixed.Cost);

        // What they do read: the drawer at its physical metal, and the shelves as counts and grams.
        Assert.Equal(DrawerHas, assets.Vault.PureGoldGrams);

        var karat14 = Assert.Single(assets.Shelf.Rows, r => r.Purity == Karat.Karat14);
        Assert.Equal(2, karat14.ProductCount);
        Assert.Equal(5.00m, karat14.NetWeightGrams);
        Assert.Equal(1, assets.Shelf.IncompleteProductCount);
        Assert.Equal(1, assets.Shelf.Fixed.ProductCount);
    }

    [RequiresDockerFact]
    public async Task AStockOfficer_PricesTheStockAndSoReadsItsHas()
    {
        var shop = await SeedAsync();

        // CanSeeProductCost is wider than the admins and has to be: a stock officer types the işçilik in
        // when they add a piece, so withholding the figure it produces would hide nothing from them.
        var officer = new FakeCurrentUser
        {
            Role = AppRoles.StockOfficer,
            StoreId = shop.StoreId,
            UserId = shop.CounterUserId,
        };
        var assets = await ReadAsync(officer);

        Assert.Equal(RingHas + BraceletHas, assets.Shelf.FineCostGoldGrams);
        Assert.Equal(DrawerHas + RingHas + BraceletHas, assets.FineGoldGrams);
    }
}
