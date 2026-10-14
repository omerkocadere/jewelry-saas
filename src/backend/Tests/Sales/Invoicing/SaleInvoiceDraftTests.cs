using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Sales.Invoicing;

/// <summary>
/// The invoice a fiş would get — or why it gets none. What is taxed how comes from the fiş's kind; who it is issued to,
/// from the customer's card; and the one who issues it may change the share and the rate before it goes.
/// </summary>
public class SaleInvoiceDraftTests
{
    private static readonly DateTimeOffset SoldAt = new(2026, 10, 3, 14, 30, 0, TimeSpan.FromHours(3));

    private static readonly IReadOnlyDictionary<int, string> NoCoins = new Dictionary<int, string>();

    private static Counterparty Person(string? nationalId = "12345678901") =>
        new()
        {
            FullName = "Mehmet Demir",
            Type = CounterpartyType.Individual,
            NationalId = nationalId,
            Address = "Bağdat Cad. 10",
            City = "İstanbul",
            Email = "mehmet@example.com",
            PhoneNumber = "+905320000000",
        };

    private static Counterparty Company(string? taxNumber = "9876543210") =>
        new()
        {
            FullName = "Parlak Kuyumculuk AŞ",
            Type = CounterpartyType.Corporate,
            TaxNumber = taxNumber,
            TaxOffice = "Beşiktaş",
            City = "İstanbul",
        };

    private static Product Piece(
        string name,
        PricingMode mode = PricingMode.GramBased,
        MetalType? metal = MetalType.Gold
    ) =>
        new()
        {
            Code = "YZK-0001",
            ProductName = name,
            PricingMode = mode,
            MetalType = metal,
            FixedCostInfo = mode == PricingMode.FixedCost ? new FixedCostInfo(6_000m, DisplayCurrency.TRY) : null,
        };

    private static SaleDocumentItem Sold(string name, decimal price) =>
        SaleDocumentItem.ForProduct(Piece(name), price, pureGoldGrams: 1m, fineValue: 1m);

    private static SaleDocumentItem SoldAtFixedCost(string name, decimal price) =>
        SaleDocumentItem.ForFixedCostProduct(
            Piece(name, PricingMode.FixedCost, metal: null),
            price,
            DisplayCurrency.TRY,
            new Dictionary<DisplayCurrency, decimal?>()
        );

    private static SaleDocumentItem FromTheDrawer(ValuableRef asset, decimal quantity, decimal unitPrice) =>
        SaleDocumentItem.ForValuable(
            asset,
            LinePricing.Of(PriceBasis.PerUnit, quantity, unitPrice),
            pureGoldGrams: 0m,
            fineValue: null
        );

    private static SaleDocument Fis(
        SaleKind kind,
        SaleDocumentItem[] items,
        SaleDocumentTender[]? tenders = null,
        bool withCounterparty = true
    )
    {
        // Paid in full unless the test says how: a fiş left open has to name a customer, and is another test's subject.
        var goods = items.Sum(i => i.LineTotal);
        return SaleDocument.Complete(
            "2026-00042",
            storeId: 1,
            vaultId: 1,
            counterpartyId: withCounterparty ? 7 : null,
            DisplayCurrency.TRY,
            kind,
            items,
            tenders ?? [FisLines.Taken(goods)],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, kind == SaleKind.Silver ? 60m : null, 0m),
            new SaleDocumentContext(SoldAt, null, "Ayşe"),
            IdentificationStamps.Small
        );
    }

    private static SaleDocument AGoldFis() => Fis(SaleKind.Gold, [Sold("22 Ayar Bilezik", 10_000m)]);

    private static Result<InvoiceDraft> Prepare(
        SaleDocument fis,
        Counterparty? counterparty = null,
        InvoicingSettings? settings = null,
        decimal? share = null,
        decimal? vat = null,
        IReadOnlyDictionary<int, string>? coins = null
    ) =>
        SaleInvoiceDraft.Prepare(
            settings ?? Settings(),
            fis,
            counterparty ?? Person(),
            coins ?? NoCoins,
            new SaleInvoiceTerms(share, vat)
        );

    /// <summary>A shop invoicing through PayFlex's test environment, with the prefixes its account was saved with.</summary>
    private static InvoicingSettings ThroughPayFlex(string? counterPrefix)
    {
        var settings = Settings();
        settings.SetPayFlexAccount(
            new PayFlexAccount(PayFlexEnvironment.Test, 4242, "kuyumcu", "ARI", counterPrefix, "KGF", "defaultgb"),
            "ciphertext",
            Now
        );
        Assert.True(settings.ChangeMode(InvoicingMode.PayFlexTest).IsSuccess);
        return settings;
    }

    [Fact]
    public void APersonsFis_IsRefused_WhileTheAccountHasNoCounterPrefixToNumberItFrom()
    {
        // A person's invoice is always an e-Arşiv, so this is known before PayFlex is asked — and said by the
        // preview, rather than by the issue after the button was pressed.
        var refused = Prepare(AGoldFis(), Person(), ThroughPayFlex(counterPrefix: null));

        Assert.Equal(InvoicingErrors.PayFlexCounterPrefixMissing, refused.Error);
        Assert.True(Prepare(AGoldFis(), Person(), ThroughPayFlex(counterPrefix: "KGA")).IsSuccess);
    }

    [Fact]
    public void ACompanysFis_IsLeftToTheIssue_WhichAsksPayFlexWhatKindOfInvoiceItGets()
    {
        // Registered for e-Fatura, it is numbered from the e-Fatura prefix and needs no counter one; only PayFlex
        // knows whether it is.
        Assert.True(Prepare(AGoldFis(), Company(), ThroughPayFlex(counterPrefix: null)).IsSuccess);
    }

    [Fact]
    public void TheDemo_NumbersItsOwnInvoices_AndAsksForNoPrefix()
    {
        var settings = Settings();
        settings.SetPayFlexAccount(
            new PayFlexAccount(PayFlexEnvironment.Test, 4242, "kuyumcu", "ARI", null, "KGF", "defaultgb"),
            "ciphertext",
            Now
        );

        Assert.True(Prepare(AGoldFis(), Person(), settings).IsSuccess);
    }

    [Fact]
    public void AGoldFis_IsTheSpecialBaseOfGold_AtTheShopsShare()
    {
        var draft = Prepare(AGoldFis()).Value;

        var plan = Assert.IsType<SpecialBasePlan>(draft.Plan);
        Assert.Equal(
            (TaxScheme.GoldSpecialBase, 10_000m, 20m, 20m),
            (plan.Scheme, plan.Total, plan.LaborSharePercent, plan.VatPercent)
        );
        Assert.Equal((1_666.67m, 333.33m), (plan.SpecialBase, plan.Vat));
        Assert.Equal("22 Ayar Bilezik × 1", InvoicedItem.Describe(plan.Items));
    }

    [Fact]
    public void ACounterSale_HasNoPaymentToName_AndWasSoldWhenTheFisWasRungUp()
    {
        var draft = Prepare(AGoldFis()).Value;

        Assert.Null(draft.Payment);
        Assert.Equal(SoldAt, draft.SoldAt);
    }

    [Fact]
    public void TheShareAndTheRate_AreTheIssuersToChange()
    {
        var plan = Assert.IsType<SpecialBasePlan>(Prepare(AGoldFis(), share: 35m, vat: 10m).Value.Plan);

        Assert.Equal((35m, 10m, 3_500m), (plan.LaborSharePercent, plan.VatPercent, plan.LaborGross));
        Assert.Equal((3_181.82m, 318.18m), (plan.SpecialBase, plan.Vat));
    }

    [Fact]
    public void GoldCoinsAndBars_AreInvoicedAsJewelryIs()
    {
        // The owner's rule: a bar is invoiced the way a coin is — under gold's special base, at the shop's share.
        var fis = Fis(
            SaleKind.Gold,
            [
                FromTheDrawer(ValuableRef.Coin(3), quantity: 2m, unitPrice: 11_000m),
                FromTheDrawer(ValuableRef.Gold(Karat.Karat24), quantity: 10m, unitPrice: 7_000m),
            ]
        );

        var plan = Assert.IsType<SpecialBasePlan>(
            Prepare(fis, coins: new Dictionary<int, string> { [3] = GoldCoinCatalog.CeyrekYeni }).Value.Plan
        );

        Assert.Equal((TaxScheme.GoldSpecialBase, 92_000m), (plan.Scheme, plan.Total));
        Assert.Equal("Yeni Çeyrek × 2, Külçe Altın 24 Ayar (gr) × 10", InvoicedItem.Describe(plan.Items));
    }

    [Fact]
    public void ASilverFis_IsTheSpecialBaseOfSilver()
    {
        var fis = Fis(
            SaleKind.Silver,
            [SaleDocumentItem.ForProduct(Piece("Gümüş Bileklik", metal: MetalType.Silver), 2_000m, 0m, 1m)]
        );

        var plan = Assert.IsType<SpecialBasePlan>(Prepare(fis).Value.Plan);

        Assert.Equal(TaxScheme.SilverSpecialBase, plan.Scheme);
        Assert.Equal(["Gümüş", "İşçilik"], plan.Lines.Select(l => l.Name));
    }

    [Fact]
    public void AFixedCostFis_IsAStandardInvoice_ALinePerPiece_TaxedOnAllOfIt()
    {
        var fis = Fis(SaleKind.FixedCost, [SoldAtFixedCost("Saat", 12_000m), SoldAtFixedCost("Kordon", 600m)]);

        var plan = Assert.IsType<StandardPlan>(Prepare(fis).Value.Plan);

        Assert.Equal((12_600m, 2_100m, 20m), (plan.Total, plan.Vat, plan.VatPercent));
        Assert.Equal([("Saat", 10_000m), ("Kordon", 500m)], plan.Lines.Select(l => (l.Name, l.Amount)));
    }

    [Fact]
    public void AFixedCostFis_NeedsNoShare_AndIgnoresOne()
    {
        var fis = Fis(SaleKind.FixedCost, [SoldAtFixedCost("Saat", 12_000m)]);
        var noShare = new InvoicingSettings();
        noShare.UpdateRule(null, TaxSchemes.DefaultOnlineItemName, Seller, new ShippingCarrier());

        Assert.IsType<StandardPlan>(Prepare(fis, settings: noShare).Value.Plan);
        Assert.Equal(2_000m, Prepare(fis, share: 50m).Value.Plan.Vat);
    }

    [Fact]
    public void TheTotal_IsWhatWasSold_ChangeHandedBackLeftOut()
    {
        // A 9.500 TL ring paid with a 10.000 TL note: the 500 TL of change is a line of the fiş, and none of the invoice.
        var fis = Fis(SaleKind.Gold, [Sold("Yüzük", 9_500m), FisLines.Given(500m)], [FisLines.Taken(10_000m)]);

        var plan = Prepare(fis).Value.Plan;

        Assert.Equal(9_500m, plan.Total);
        Assert.Equal("Yüzük × 1", InvoicedItem.Describe(plan.Items));
    }

    [Fact]
    public void WithoutAShare_AGoldFisCannotBeFigured_UntilOneIsGiven()
    {
        var noShare = new InvoicingSettings();
        noShare.UpdateRule(null, TaxSchemes.DefaultOnlineItemName, Seller, new ShippingCarrier());

        Assert.Equal(InvoicingErrors.SaleLaborShareRequired, Prepare(AGoldFis(), settings: noShare).Error);
        Assert.Equal(
            25m,
            Assert
                .IsType<SpecialBasePlan>(Prepare(AGoldFis(), settings: noShare, share: 25m).Value.Plan)
                .LaborSharePercent
        );
    }

    [Fact]
    public void AShopWithoutItsSeller_IssuesNothing() =>
        Assert.Equal(InvoicingErrors.SettingsIncomplete, Prepare(AGoldFis(), settings: new InvoicingSettings()).Error);

    [Fact]
    public void ACounterSale_NeedsNeitherCarrierNorWebAddress()
    {
        var counterOnly = new InvoicingSettings();
        counterOnly.UpdateRule(
            20m,
            TaxSchemes.DefaultOnlineItemName,
            Seller with
            {
                WebAddress = "",
            },
            new ShippingCarrier()
        );

        Assert.True(Prepare(AGoldFis(), settings: counterOnly).IsSuccess);
    }

    [Fact]
    public void TheFissOwnRefusal_ComesBeforeTheShopsSettings()
    {
        var cancelled = AGoldFis();
        cancelled.Cancel(SoldAt, 1, "Ayşe");

        Assert.Equal(InvoicingErrors.SaleCancelled, Prepare(cancelled, settings: new InvoicingSettings()).Error);
    }

    [Fact]
    public void AFisWithNoCustomer_IsNotInvoiced() =>
        Assert.Equal(
            InvoicingErrors.SaleCounterpartyRequired,
            SaleInvoiceDraft
                .Prepare(
                    Settings(),
                    Fis(SaleKind.Gold, [Sold("Yüzük", 1_000m)], withCounterparty: false),
                    counterparty: null,
                    NoCoins,
                    SaleInvoiceTerms.Defaults
                )
                .Error
        );

    [Fact]
    public void AnExchange_IsNotInvoicedHere()
    {
        var exchange = Fis(
            SaleKind.Gold,
            [Sold("Bilezik", 10_000m)],
            [FisLines.Taken(4_000m), FisLines.Taken(6_000m, pureGoldGrams: 1m)]
        );

        Assert.Equal(InvoicingErrors.SaleNotASale, Prepare(exchange).Error);
    }

    [Fact]
    public void APerson_IsNamedByTheirTckn_AndTheirCard()
    {
        var buyer = Prepare(AGoldFis()).Value.Buyer;

        Assert.False(buyer.IsCompany);
        Assert.Equal(("12345678901", "Mehmet", "Demir"), (buyer.IdentityNumber, buyer.FirstName, buyer.FamilyName));
        Assert.Null(buyer.Title);
        Assert.Equal(
            ("Bağdat Cad. 10", "-", "İstanbul", "Türkiye"),
            (buyer.AddressLine, buyer.District, buyer.City, buyer.Country)
        );
        Assert.Equal(("mehmet@example.com", "+905320000000"), (buyer.Email, buyer.Phone));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234")]
    public void APersonWithoutAValidTckn_IsGibsUnidentifiedPerson(string? nationalId) =>
        // Nobody is made to give a TCKN to be handed an invoice.
        Assert.Equal(
            InvoiceBuyer.UnidentifiedPerson,
            Prepare(AGoldFis(), Person(nationalId)).Value.Buyer.IdentityNumber
        );

    [Fact]
    public void ACompany_IsBilledByItsTaxNumber_UnderItsName()
    {
        var buyer = Prepare(AGoldFis(), Company("987 654 3210")).Value.Buyer;

        Assert.True(buyer.IsCompany);
        Assert.False(buyer.IsPerson);
        Assert.Equal(
            ("9876543210", "Parlak Kuyumculuk AŞ", "Beşiktaş"),
            (buyer.IdentityNumber, buyer.Title, buyer.TaxOffice)
        );
        Assert.Equal(("-", "İstanbul"), (buyer.AddressLine, buyer.City));
    }

    [Fact]
    public void ASoleTraderTaxedUnderATckn_IsTheBusiness_AndThePersonBehindIt()
    {
        var buyer = Prepare(AGoldFis(), Company("11223344556")).Value.Buyer;

        Assert.True(buyer.IsCompany);
        Assert.True(buyer.IsPerson);
        Assert.Equal("11223344556", buyer.IdentityNumber);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("123456789012")]
    public void ACompanyWithoutAValidTaxNumber_IsRefused(string? taxNumber) =>
        // A company is billed to a tax number or not at all: it cannot be GİB's unidentified person.
        Assert.Equal(InvoicingErrors.SaleCounterpartyTaxNumberInvalid, Prepare(AGoldFis(), Company(taxNumber)).Error);

    [Fact]
    public void ThePreview_IsGivenEverythingButTheFigures_WhileTheShareIsUnknown()
    {
        var noShare = new InvoicingSettings();
        noShare.UpdateRule(null, TaxSchemes.DefaultOnlineItemName, Seller, new ShippingCarrier());

        var basis = SaleInvoiceDraft.BasisOf(noShare, AGoldFis(), Person(), NoCoins).Value;

        Assert.Equal((TaxScheme.GoldSpecialBase, 10_000m), (basis.Scheme, basis.Total));
        Assert.Null(basis.DefaultLaborSharePercent);
        Assert.Equal("Mehmet Demir", basis.Buyer.DisplayName);
        Assert.Equal(InvoicingErrors.SaleLaborShareRequired, basis.Plan(SaleInvoiceTerms.Defaults).Error);
    }
}
