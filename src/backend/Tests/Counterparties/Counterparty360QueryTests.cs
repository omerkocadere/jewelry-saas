using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.Counterparties.GetCounterparty360;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Counterparties;

/// <summary>
/// The has a customer has bought, as their fişler valued it — and only for a reader who may see it.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because the figure is a grouped read over the item lines'
/// stored <c>FineValue</c>, split by the fiş's register, with money handed back and fixed-cost fişler
/// left out. The endpoint is open to the counter, so the seller's answer is pinned here as well as the
/// owner's.</para>
///
/// <para>Mehmet bought a gold ring (1,714 has) and a silver bracelet (45,000 has gümüş), a watch, and
/// once sold the tenant a hurda for ₺10.000 — metal that went the other way, and must not count. Ahmet
/// bought a ring too, which is not Mehmet's. Zeynep bought a valued ring and a piece nobody could
/// value.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class Counterparty360QueryTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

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

    private sealed record People(int Mehmet, int Ahmet, int Zeynep);

    private sealed record Seeded(int StoreId, int VaultId);

    private static SaleDocumentTender LiraIn(decimal amount, FineSettlement settlement) =>
        SaleDocumentTender.Take(TenderKind.Cash, Lira, LinePricing.Of(PriceBasis.PerUnit, amount, 1m), 0m, settlement);

    private static SaleDocument Close(
        Seeded tenant,
        string no,
        int counterpartyId,
        SaleKind kind,
        SaleDocumentItem[] items,
        SaleDocumentTender[] tenders
    )
    {
        var fis = SaleDocument.Complete(
            no,
            tenant.StoreId,
            tenant.VaultId,
            counterpartyId,
            DisplayCurrency.TRY,
            kind,
            items,
            tenders,
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, kind == SaleKind.Silver ? 60m : null, 0m),
            new SaleDocumentContext(ReadAt, null, "Ayşe"),
            IdentificationStamps.Small
        );

        fis.TenantId = Tenant;
        return fis;
    }

    private async Task<People> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        // Each test owns the tables it reads, and what hangs off them: a neighbour on the container
        // writes drawer history, which holds a drawer in place.
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Counterparties.ExecuteDeleteAsync();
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
        var category = new Category { Code = "YZK", Name = "Yüzük" };
        db.Stores.Add(store);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var vault = Vault.OpenDrawer("Kasa", store.Id);
        vault.TenantId = Tenant;
        db.Vaults.Add(vault);

        Counterparty Person(string name) =>
            new()
            {
                TenantId = Tenant,
                FullName = name,
                Type = CounterpartyType.Individual,
            };

        var mehmet = Person("Mehmet Demir");
        var ahmet = Person("Ahmet Yılmaz");
        var zeynep = Person("Zeynep Kaya");
        db.Counterparties.AddRange(mehmet, ahmet, zeynep);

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
        var otherRing = Piece("YZK-0002", PricingMode.GramBased, MetalType.Gold);
        var zeynepsRing = Piece("YZK-0003", PricingMode.GramBased, MetalType.Gold);
        var unvalued = Piece("YZK-0004", PricingMode.GramBased, MetalType.Gold);
        var bracelet = Piece("BLK-0001", PricingMode.GramBased, MetalType.Silver);
        var watch = Piece("SAT-0001", PricingMode.FixedCost, null);
        db.Products.AddRange(ring, otherRing, zeynepsRing, unvalued, bracelet, watch);
        await db.SaveChangesAsync();

        var tenant = new Seeded(store.Id, vault.Id);

        db.SaleDocuments.AddRange(
            Close(
                tenant,
                "2026-00001",
                mehmet.Id,
                SaleKind.Gold,
                [SaleDocumentItem.ForProduct(ring, 12_000m, 1.170m, 1.714m)],
                [LiraIn(12_000m, GoldFis)]
            ),
            Close(
                tenant,
                "2026-00002",
                mehmet.Id,
                SaleKind.Silver,
                [SaleDocumentItem.ForProduct(bracelet, 3_000m, 0m, 45.000m)],
                [LiraIn(3_000m, SilverFis)]
            ),
            Close(
                tenant,
                "2026-00003",
                mehmet.Id,
                SaleKind.FixedCost,
                [
                    SaleDocumentItem.ForFixedCostProduct(
                        watch,
                        9_000m,
                        DisplayCurrency.TRY,
                        new Dictionary<DisplayCurrency, decimal?>()
                    ),
                ],
                [LiraIn(9_000m, FixedCostFis)]
            ),
            // Mehmet sells the tenant a hurda: the lira is an item line, the metal a tender.
            Close(
                tenant,
                "2026-00004",
                mehmet.Id,
                SaleKind.Gold,
                [
                    SaleDocumentItem.ForValuable(
                        Lira,
                        LinePricing.Of(PriceBasis.PerUnit, 10_000m, 1m),
                        0m,
                        GoldFis.Of(Lira, 10_000m)
                    ),
                ],
                [
                    SaleDocumentTender.Take(
                        TenderKind.Gold,
                        ValuableRef.Gold(Karat.Karat14),
                        LinePricing.Of(PriceBasis.Lot, 2.60m, 10_000m),
                        PureMetal.GoldGrams(Karat.Karat14, 2.60m),
                        GoldFis
                    ),
                ]
            ),
            Close(
                tenant,
                "2026-00005",
                ahmet.Id,
                SaleKind.Gold,
                [SaleDocumentItem.ForProduct(otherRing, 20_000m, 2.000m, 2.857m)],
                [LiraIn(20_000m, GoldFis)]
            ),
            Close(
                tenant,
                "2026-00006",
                zeynep.Id,
                SaleKind.Gold,
                [
                    SaleDocumentItem.ForProduct(zeynepsRing, 12_000m, 1.170m, 1.714m),
                    SaleDocumentItem.ForProduct(unvalued, 5_000m, 0m, null),
                ],
                [LiraIn(17_000m, GoldFis)]
            )
        );
        await db.SaveChangesAsync();

        return new People(mehmet.Id, ahmet.Id, zeynep.Id);
    }

    private async Task<Counterparty360Dto> CardAsync(int counterpartyId, ICurrentUser reader)
    {
        await using var context = fixture.CreateContext(reader);

        var handler = new GetCounterparty360QueryHandler(
            context,
            reader,
            new FixedTimeProvider(new DateTimeOffset(2026, 9, 16, 12, 0, 0, TimeSpan.Zero))
        );

        var result = await handler.Handle(new GetCounterparty360Query(counterpartyId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        return result.Value;
    }

    [RequiresDockerFact]
    public async Task AnAdmin_ReadsTheHasEachRegisterSoldThem_AndNothingThatCameTheOtherWay()
    {
        var people = await SeedAsync();

        var card = await CardAsync(people.Mehmet, new FakeCurrentUser());

        // The ring's has and the bracelet's, each in its own register. Not the hurda they sold the
        // tenant, not the lira handed back for it, not the watch, and not Ahmet's ring.
        Assert.Equal(
            [
                new FineTotalDto(SettlementUnit.PureGoldGram, 1.714m),
                new FineTotalDto(SettlementUnit.PureSilverGram, 45.000m),
            ],
            card.HasBought
        );
        Assert.Equal(4, card.DocumentCount);
    }

    [RequiresDockerFact]
    public async Task ASeller_ReadsWhatTheyPaidAndHowOften_AndNoHas()
    {
        var people = await SeedAsync();

        var admin = await CardAsync(people.Mehmet, new FakeCurrentUser());
        var seller = await CardAsync(people.Mehmet, new FakeCurrentUser { Role = AppRoles.StoreStaff });

        // Withheld, not unknown: no register is listed at all, where the owner reads two.
        Assert.Empty(seller.HasBought);
        Assert.Equal(2, admin.HasBought.Count);

        // Everything the counter rang up agrees.
        Assert.Equal(admin.TotalPurchases, seller.TotalPurchases);
        Assert.Equal(admin.DocumentCount, seller.DocumentCount);
        Assert.Equal(admin.LastPurchaseAt, seller.LastPurchaseAt);
        Assert.Equal(admin.FullName, seller.FullName);
    }

    [RequiresDockerFact]
    public async Task OneUnvaluedPiece_LeavesItsRegisterUnknown_NeverAPartialSum()
    {
        var people = await SeedAsync();

        var card = await CardAsync(people.Zeynep, new FakeCurrentUser());

        // 1,714 would be a has the customer never bought: the other piece went too, at a value nobody
        // knows.
        Assert.Equal([new FineTotalDto(SettlementUnit.PureGoldGram, null)], card.HasBought);
    }
}
