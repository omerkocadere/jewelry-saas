using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Application.Reports.GetTenantReport;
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

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// A shop that takes in exactly what it sells reads flat on the stock-flow chart.
/// </summary>
/// <remarks>
/// <para><b>The one assertion that spans both reports.</b> The chart draws
/// <c>TenantReportDto.DailyAdded</c> against <c>SalesReportDto.Daily</c> as "what came in against what
/// went out", and two bars in one pair have to be the same substance. They come from two handlers, two
/// cache tags and two projections, so nothing but a test asserting them against each other can hold them
/// together — and the failure mode is silent: the chart simply draws a shop that is not emptying out as
/// one that is.</para>
///
/// <para><b>The fixture is the flat case.</b> One ring, taken in and sold on the same day at what its own
/// card says it is worth. Both series must read 1,714 — and the nominal figure the intake side used to
/// carry, 1,170, must appear on neither, which is what makes this fail if either side reverts.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class StockFlowPairingTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Now = new(2026, 9, 19, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The day the ring was both taken in and sold.</summary>
    private static readonly DateTimeOffset TradedOn = new(2026, 9, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Two grams of 14K at 272 milyem: <c>(0,272 + 0,585) × 2,00 = 1,714</c>.</summary>
    private const decimal RingHas = 1.714m;

    /// <summary>The same ring's metal alone: <c>0,585 × 2,00 = 1,170</c> — what neither side may read.</summary>
    private const decimal RingMetal = 1.170m;

    private sealed record Both(TenantReportDto Stock, SalesReportDto Sales);

    private async Task<Both> ReadAsync()
    {
        await using (var db = fixture.CreateContext())
        {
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
            db.Stores.Add(store);
            db.Categories.Add(rings);
            await db.SaveChangesAsync();

            var vault = Vault.OpenDrawer("Kasa", store.Id);
            vault.TenantId = Tenant;
            db.Vaults.Add(vault);
            await db.SaveChangesAsync();

            var ring = new Product
            {
                TenantId = Tenant,
                StoreId = store.Id,
                CategoryId = rings.Id,
                Code = "YUZ-0001",
                State = ProductState.Active,
                Created = TradedOn,
                PricingMode = PricingMode.GramBased,
                MetalType = MetalType.Gold,
                Purity = Karat.Karat14,
                GrossWeight = 2.00m,
                NetWeight = 2.00m,
                Workmanship = 0.272m,
            };

            db.Products.Add(ring);
            await db.SaveChangesAsync();

            // Sold at what its card says it is worth, which is what a fiş seals: FineValuation.OfProduct
            // is ProductCost over the same five columns.
            Assert.Equal(RingHas, ProductCost.PureGoldOf(ring));

            ring.MarkSold(12_000m, DisplayCurrency.TRY, TradedOn, null, "Ayşe");

            var fis = SaleDocument.Complete(
                "2026-00001",
                store.Id,
                vault.Id,
                counterpartyId: null,
                DisplayCurrency.TRY,
                SaleKind.Gold,
                [SaleDocumentItem.ForProduct(ring, 12_000m, RingMetal, RingHas)],
                [FisLines.Taken(12_000m)],
                LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
                new SaleSeal(7_000m, PureGoldRateSource.Feed, null, 0m),
                new SaleDocumentContext(TradedOn, null, "Ayşe"),
                IdentificationStamps.Small
            );
            fis.TenantId = Tenant;

            db.SaleDocuments.Add(fis);
            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext();
        var clock = new FixedTimeProvider(Now);

        var stock = await new GetTenantReportQueryHandler(context, clock).Handle(
            new GetTenantReportQuery(),
            CancellationToken.None
        );
        var sales = await new GetSalesReportQueryHandler(
            context,
            new FakeCurrentUser(),
            SeededGoldCoinCatalog.Over(context),
            clock
        ).Handle(new GetSalesReportQuery(), CancellationToken.None);

        return new Both(stock.Value, sales.Value);
    }

    [RequiresDockerFact]
    public async Task WhatCameInAndWhatWentOut_AreMeasuredInTheSameHas()
    {
        var (stock, sales) = await ReadAsync();

        var day = DateOnly.FromDateTime(TradedOn.UtcDateTime);
        var added = Assert.Single(stock.DailyAdded, d => d.Date == day);
        var sold = Assert.Single(sales.Daily, d => d.Date == day);

        // The shelf figures: intake is barcoded pieces coming on to the shelf, so it is set beside what
        // left the shelf — never beside a coin sold out of the drawer.
        Assert.Equal(RingHas, added.FineCostGoldGrams);
        Assert.Equal(RingHas, sold.ShelfFineValueGoldGrams);

        // The reading the chart takes: a shop that took in what it sold is flat, to the milligram.
        Assert.Equal(0m, added.FineCostGoldGrams - sold.ShelfFineValueGoldGrams);

        // And neither side is the metal alone. Nominal on the intake side only — the shape this replaced —
        // would have drawn this shop as 0,544 g down on the week, every week.
        Assert.NotEqual(RingMetal, added.FineCostGoldGrams);
        Assert.NotEqual(RingMetal, sold.ShelfFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task TheIntakeSeriesCountsAPieceItHasAlreadySold()
    {
        var (stock, _) = await ReadAsync();

        // Counted on Created over every state: a piece taken in in March and sold in April was still taken
        // in in March, and a series that erased it the day it sold could not be read against the sold one.
        // Here that is the same day, so the shelf is empty and the intake series is not.
        Assert.Equal(0, stock.TotalProducts);
        Assert.Equal(0m, stock.TotalFineCostGoldGrams);

        var added = Assert.Single(stock.DailyAdded);
        Assert.Equal(1, added.ProductCount);
        Assert.Equal(RingHas, added.FineCostGoldGrams);
    }
}
