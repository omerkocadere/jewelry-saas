using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.GetSalesSummary;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// The day summary's goods, in the has the fişler were valued at — and only for a reader who may see it.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because the has is a grouped read over the lines' stored
/// <c>FineValue</c>, split by the fiş's register, with the unvalued lines counted beside the sum. The
/// fold that follows is pinned without a database in <see cref="SaleFlowTests"/>; this pins what SQL
/// hands it and who gets to see it.</para>
///
/// <para>Monday: a gold ring (1,714 has) sold for a 14K hurda (1,482) and ₺2.000; a silver bracelet
/// (45,000 has gümüş) sold for ₺3.000; a watch sold for ₺9.000. Tuesday: a gold piece nobody could
/// value, sold for ₺5.000, and a hurda (1,482) bought for ₺10.000 counted out.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class SalesSummaryQueryTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateOnly Monday = new(2026, 9, 14);
    private static readonly DateOnly Tuesday = new(2026, 9, 15);

    private static readonly DateTimeOffset ReadAt = new(2026, 9, 14, 9, 0, 0, TimeSpan.Zero);

    private static readonly ValuationBoard Board = new()
    {
        GoldRates = new Dictionary<DisplayCurrency, FineRate>
        {
            [DisplayCurrency.TRY] = new(7_000m, PureGoldRateSource.Feed, ReadAt),
        },
        SilverRates = new Dictionary<DisplayCurrency, FineRate>
        {
            [DisplayCurrency.TRY] = new(60m, PureGoldRateSource.Feed, ReadAt),
        },
        FineConversions = Boards.Conversions(scrap: new Dictionary<Karat, decimal> { [Karat.Karat14] = 0.570m }),
    };

    private static readonly FineSettlement GoldFis = new(FineMetal.Gold, Board);
    private static readonly FineSettlement SilverFis = new(FineMetal.Silver, Board);
    private static readonly FineSettlement FixedCostFis = new(null, Board);

    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);

    private static FineTotalDto GoldHas(decimal? amount) => new(SettlementUnit.PureGoldGram, amount);

    private static FineTotalDto SilverHas(decimal? amount) => new(SettlementUnit.PureSilverGram, amount);

    private sealed record Seeded(
        int StoreId,
        int VaultId,
        Product Ring,
        Product Unvalued,
        Product Bracelet,
        Product Watch
    );

    private static SaleDocumentTender LiraIn(decimal amount, FineSettlement settlement) =>
        SaleDocumentTender.Take(TenderKind.Cash, Lira, LinePricing.Of(PriceBasis.PerUnit, amount, 1m), 0m, settlement);

    private static SaleDocumentTender HurdaIn(decimal amount) =>
        SaleDocumentTender.Take(
            TenderKind.Gold,
            ValuableRef.Gold(Karat.Karat14),
            LinePricing.Of(PriceBasis.Lot, 2.60m, amount),
            PureMetal.GoldGrams(Karat.Karat14, 2.60m),
            GoldFis
        );

    private static SaleDocument Close(
        Seeded tenant,
        string no,
        DateOnly day,
        SaleKind kind,
        SaleDocumentItem[] items,
        SaleDocumentTender[] tenders
    )
    {
        var fis = SaleDocument.Complete(
            no,
            tenant.StoreId,
            tenant.VaultId,
            counterpartyId: null,
            DisplayCurrency.TRY,
            kind,
            items,
            tenders,
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, kind == SaleKind.Silver ? 60m : null, 0m),
            new SaleDocumentContext(
                new DateTimeOffset(day.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero),
                null,
                "Ayşe"
            ),
            IdentificationStamps.Small
        );

        fis.TenantId = Tenant;
        return fis;
    }

    /// <summary>Seeds the tenant and both days, and returns the seller assigned to its drawer.</summary>
    private async Task<FakeCurrentUser> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        // A drawer's history holds it in place, and a neighbour on the container writes some.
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

        var seller = await CounterSeller.EnsureAsync(db);

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        var category = new Category { Code = "YZK", Name = "Yüzük" };
        db.Stores.Add(store);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var vault = Vault.OpenDrawer("Kasa", store.Id);
        vault.TenantId = Tenant;
        vault.AssignedUsers.Add(new VaultUser { UserId = seller.UserId!.Value });
        db.Vaults.Add(vault);

        Product Piece(string code, PricingMode mode, MetalType? metal) =>
            new()
            {
                TenantId = Tenant,
                StoreId = store.Id,
                CategoryId = category.Id,
                Code = code,
                PricingMode = mode,
                MetalType = metal,
                FixedCostInfo = mode == PricingMode.FixedCost ? new FixedCostInfo(6_000m, DisplayCurrency.TRY) : null,
            };

        var ring = Piece("YZK-0001", PricingMode.GramBased, MetalType.Gold);
        var unvalued = Piece("YZK-0002", PricingMode.GramBased, MetalType.Gold);
        var bracelet = Piece("BLK-0001", PricingMode.GramBased, MetalType.Silver);
        var watch = Piece("SAT-0001", PricingMode.FixedCost, null);
        db.Products.AddRange(ring, unvalued, bracelet, watch);
        await db.SaveChangesAsync();

        var tenant = new Seeded(store.Id, vault.Id, ring, unvalued, bracelet, watch);

        db.SaleDocuments.AddRange(
            Close(
                tenant,
                "2026-00001",
                Monday,
                SaleKind.Gold,
                [SaleDocumentItem.ForProduct(tenant.Ring, 12_000m, 1.170m, 1.714m)],
                [HurdaIn(10_000m), LiraIn(2_000m, GoldFis)]
            ),
            Close(
                tenant,
                "2026-00002",
                Monday,
                SaleKind.Silver,
                [SaleDocumentItem.ForProduct(tenant.Bracelet, 3_000m, 0m, 45.000m)],
                [LiraIn(3_000m, SilverFis)]
            ),
            Close(
                tenant,
                "2026-00003",
                Monday,
                SaleKind.FixedCost,
                [
                    SaleDocumentItem.ForFixedCostProduct(
                        tenant.Watch,
                        9_000m,
                        DisplayCurrency.TRY,
                        new Dictionary<DisplayCurrency, decimal?>()
                    ),
                ],
                [LiraIn(9_000m, FixedCostFis)]
            ),
            Close(
                tenant,
                "2026-00004",
                Tuesday,
                SaleKind.Gold,
                [SaleDocumentItem.ForProduct(tenant.Unvalued, 5_000m, 0m, null)],
                [LiraIn(5_000m, GoldFis)]
            ),
            Close(
                tenant,
                "2026-00005",
                Tuesday,
                SaleKind.Gold,
                [
                    SaleDocumentItem.ForValuable(
                        Lira,
                        LinePricing.Of(PriceBasis.PerUnit, 10_000m, 1m),
                        0m,
                        GoldFis.Of(Lira, 10_000m)
                    ),
                ],
                [HurdaIn(10_000m)]
            )
        );
        await db.SaveChangesAsync();

        return seller;
    }

    private async Task<SalesSummaryDto> SummaryAsync(DateOnly day, ICurrentUser reader, int? storeId = null)
    {
        await using var context = fixture.CreateContext(reader);

        var handler = new GetSalesSummaryQueryHandler(
            context,
            reader,
            new FixedTimeProvider(new DateTimeOffset(2026, 9, 16, 12, 0, 0, TimeSpan.Zero))
        );

        var result = await handler.Handle(
            new GetSalesSummaryQuery
            {
                From = day,
                To = day,
                StoreId = storeId,
            },
            CancellationToken.None
        );

        return result.Value;
    }

    [RequiresDockerFact]
    public async Task NarrowedToAStore_OnlyThatStoresFislerAreSummed()
    {
        await SeedAsync();

        int storeId;
        await using (var db = fixture.CreateContext())
            storeId = await db.Stores.Select(s => s.Id).SingleAsync();

        var whole = await SummaryAsync(Monday, new FakeCurrentUser());
        var store = await SummaryAsync(Monday, new FakeCurrentUser(), storeId);
        var elsewhere = await SummaryAsync(Monday, new FakeCurrentUser(), storeId + 1_000_000);

        // The tenant has one store, so its day is the tenant's day — every figure, not only the count.
        Assert.Equal(3, store.DocumentCount);
        Assert.Equal(whole.Money.Received.Amount, store.Money.Received.Amount);
        Assert.Equal(whole.Goods.Sold.Amount, store.Goods.Sold.Amount);

        // And a store that rang up nothing reads nothing, rather than the tenant's total.
        Assert.Equal(0, elsewhere.DocumentCount);
        Assert.Equal(0m, elsewhere.Money.Received.Amount);
        Assert.Empty(elsewhere.Goods.Sold.Rows);
    }

    [RequiresDockerFact]
    public async Task AnAdmin_ReadsEachRegistersHas_AsTheFislerValuedIt()
    {
        await SeedAsync();

        var goods = (await SummaryAsync(Monday, new FakeCurrentUser())).Goods;

        Assert.Equal([GoldHas(1.714m), SilverHas(45.000m)], goods.Sold.Fine);
        Assert.Equal([GoldHas(1.482m)], goods.Bought.Fine);

        // Bought − sold per register: the ring's has against the hurda's, and a silver register the
        // buying side never touched.
        Assert.Equal([GoldHas(-0.232m), SilverHas(-45.000m)], goods.Net);
    }

    [RequiresDockerFact]
    public async Task SilverLandsInHasGumus_AndAWatchInNoRegisterAtAll()
    {
        await SeedAsync();

        var sold = (await SummaryAsync(Monday, new FakeCurrentUser())).Goods.Sold;

        var bracelet = sold.Rows.Single(r => r.FineUnit == SettlementUnit.PureSilverGram);
        Assert.Equal(GoodsKind.Product, bracelet.Kind);
        Assert.Equal(45.000m, bracelet.Fine);
        Assert.Equal(3_000m, bracelet.Amount);

        var watch = sold.Rows.Single(r => r.FineUnit is null);
        Assert.Null(watch.Fine);
        Assert.Equal(9_000m, watch.Amount);

        Assert.Equal(24_000m, sold.Amount);
    }

    [RequiresDockerFact]
    public async Task ASeller_GetsTheCountsAndTheMoney_AndNoHasAnywhere()
    {
        var seller = await SeedAsync();

        var admin = await SummaryAsync(Monday, new FakeCurrentUser());
        var summary = await SummaryAsync(Monday, seller);

        // The same fişler reached — the drawer is assigned to them — so everything but the has agrees.
        Assert.Equal(admin.DocumentCount, summary.DocumentCount);
        Assert.Equal(admin.Money.Received.Amount, summary.Money.Received.Amount);
        Assert.Equal(
            admin.Goods.Sold.Rows.Select(r => (r.Kind, r.FineUnit, r.LineCount, r.Amount)),
            summary.Goods.Sold.Rows.Select(r => (r.Kind, r.FineUnit, r.LineCount, r.Amount))
        );

        // Withheld, not unknown: no register is listed at all, where an admin reads each one.
        Assert.All(summary.Goods.Sold.Rows, r => Assert.Null(r.Fine));
        Assert.All(summary.Goods.Bought.Rows, r => Assert.Null(r.Fine));
        Assert.Empty(summary.Goods.Sold.Fine);
        Assert.Empty(summary.Goods.Bought.Fine);
        Assert.Empty(summary.Goods.Net);
        Assert.NotEmpty(admin.Goods.Net);
    }

    [RequiresDockerFact]
    public async Task OneUnvaluedLine_LeavesItsRegisterUnknown_NeverAPartialSum()
    {
        await SeedAsync();

        var goods = (await SummaryAsync(Tuesday, new FakeCurrentUser())).Goods;

        var piece = Assert.Single(goods.Sold.Rows);
        Assert.Null(piece.Fine);
        Assert.Equal(5_000m, piece.Amount);
        Assert.Equal([GoldHas(null)], goods.Sold.Fine);

        // The hurda bought the same day was valued, and says so; the net it would feed cannot be known.
        Assert.Equal([GoldHas(1.482m)], goods.Bought.Fine);
        Assert.Equal([GoldHas(null)], goods.Net);
    }
}
