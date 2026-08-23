using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the two line types — what leaves and what arrives.
/// </summary>
/// <remarks>
/// Both carry money the operator negotiated, so both have the same trap: a line whose own arithmetic
/// does not add up. The factories derive the total from the unit price for exactly that reason.
/// </remarks>
public class SaleDocumentLineTests
{
    // ── Items ────────────────────────────────────────────────────────────────

    [Fact]
    public void AProductLine_SnapshotsTheProductAndCountsAsOnePiece()
    {
        var product = new Product
        {
            Id = 42,
            Code = "YZK-00123",
            ProductName = "Figaro Bileklik",
            Purity = Karat.Karat22,
            GrossWeight = 12.40m,
            NetWeight = 12.10m,
        };

        var item = SaleDocumentItem.ForProduct(product, unitPrice: 100_000m, pureGoldGrams: 11.08m);

        // Snapshotted, not joined: the fiş must still print March's weight after the product is
        // edited or trashed.
        Assert.Equal("YZK-00123", item.ProductCode);
        Assert.Equal(12.10m, item.NetWeight);

        // A Product row is one physical piece. There is no quantity to choose, and offering one would
        // let a fiş sell the same ring twice.
        Assert.Equal(1m, item.Quantity);
        Assert.Equal(100_000m, item.LineTotal);
        Assert.Null(item.Asset);
    }

    [Fact]
    public void AValuableLine_DerivesItsTotalFromTheNegotiatedUnitPrice()
    {
        // Two çeyrek out at an agreed 12.500 each.
        var item = SaleDocumentItem.ForValuable(ValuableRef.Coin(3), quantity: 2m, unitPrice: 12_500m, pureGoldGrams: 3.213328m);

        Assert.Equal(25_000m, item.LineTotal);
        Assert.Equal(ValuableKind.GoldCoin, item.Asset!.Kind);
        Assert.Null(item.ProductId);
    }

    [Fact]
    public void AValuableLine_RefusesAReferenceThatDescribesNothing()
    {
        // 22-karat dollars. No price, no fine weight, no place on a count sheet.
        var nonsense = ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, Karat.Karat22, null);

        Assert.Throws<ArgumentException>(() => SaleDocumentItem.ForValuable(nonsense, 1m, 1m, 0m));
    }

    // ── Tenders ──────────────────────────────────────────────────────────────

    [Fact]
    public void AScrapTender_CarriesBothTheInstrumentAndTheSubstance()
    {
        // 34.55 g of 22K hurda taken at 868 a gram.
        var tender = SaleDocumentTender.Take(
            TenderKind.ScrapGold,
            ValuableRef.ScrapGold(Karat.Karat22),
            quantity: 34.55m,
            unitPrice: 868m,
            pureGoldGrams: 31.6478m,
            rateUsed: 6627.34m
        );

        Assert.Equal(TenderKind.ScrapGold, tender.TenderKind);
        Assert.Equal(ValuableKind.ScrapGold, tender.Kind);
        Assert.Equal(29_989.40m, tender.LineAmount);

        // No commission, so the shop keeps the line whole.
        Assert.Equal(tender.LineAmount, tender.NetAmount);
    }

    [Fact]
    public void ATenderWhoseSubstanceContradictsItsInstrument_IsRefused()
    {
        // A card made of scrap gold. It would get a drawer row nobody can count and a fine weight
        // that is not there.
        Assert.Throws<ArgumentException>(() =>
            SaleDocumentTender.Take(TenderKind.CreditCard, ValuableRef.ScrapGold(Karat.Karat22), 1m, 1m, 0m)
        );
    }

    [Fact]
    public void ACardCommissionTheShopBears_ReducesWhatTheShopKeeps()
    {
        // 25.000 over three instalments at 2.4%, shop paying — the classic counter concession.
        var tender = SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.Cash(SettlementUnit.TRY),
            quantity: 25_000m,
            unitPrice: 1m,
            pureGoldGrams: 0m,
            card: new SaleTenderCardTerms(Instalments: 3, CommissionRate: 2.4m, Bearer: CommissionBearer.Store)
        );

        Assert.Equal(25_000m, tender.LineAmount);
        Assert.Equal(24_400m, tender.NetAmount);
        Assert.Equal(3, tender.Instalments);
    }

    [Fact]
    public void ACardCommissionTheCustomerBears_LeavesTheLineWhole()
    {
        // The trap. When the customer pays the commission the card was charged more to begin with, so
        // deducting here would take the same 2.4% twice and understate the day's takings.
        var tender = SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.Cash(SettlementUnit.TRY),
            quantity: 25_000m,
            unitPrice: 1m,
            pureGoldGrams: 0m,
            card: new SaleTenderCardTerms(3, 2.4m, CommissionBearer.Customer)
        );

        Assert.Equal(25_000m, tender.NetAmount);
    }

    [Fact]
    public void ForeignCash_IsPricedAtTheAgreedRateNotTheQuotedOne()
    {
        // "Sana doları 41'den alayım" — 1.000 USD at a negotiated 41, against a market 45.71.
        var tender = SaleDocumentTender.Take(
            TenderKind.Cash,
            ValuableRef.Cash(SettlementUnit.USD),
            quantity: 1_000m,
            unitPrice: 41m,
            pureGoldGrams: 0m,
            rateUsed: 45.71m
        );

        Assert.Equal(41_000m, tender.LineAmount);

        // The market rate is kept beside it, so the shop can see later what the concession cost.
        Assert.Equal(45.71m, tender.RateUsed);
    }
}
