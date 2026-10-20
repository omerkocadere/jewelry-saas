using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// An order's total split into gold and workmanship, the workmanship being the special base (özel matrah, KDV 23) the
/// VAT is charged on — and printed as two lines, the gold at 0% and the workmanship at 20%. The figures go on a legal
/// document, so every sum has to close to the kuruş: what the lines add up to is what the customer paid.
/// </summary>
public class SpecialBasePlanTests
{
    private static SpecialBasePlan Plan(decimal total, decimal percent = 20m, params InvoicedItem[] items) =>
        SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, total, "TRY", percent, 20m, items).Value;

    private static InvoicedItem Item(string name, decimal quantity = 1m) => new() { Name = name, Quantity = quantity };

    [Fact]
    public void TheWorkmanshipShare_IncludesItsVat()
    {
        // 10.000 TL paid, 20% of it workmanship: 2.000 with its VAT in it — 1.666,67 base and 333,33 VAT. The other
        // 8.000 is the gold, which carries none.
        var plan = Plan(10_000m);

        Assert.Equal(2_000m, plan.LaborGross);
        Assert.Equal(1_666.67m, plan.SpecialBase);
        Assert.Equal(333.33m, plan.Vat);
        Assert.Equal(8_000m, plan.Lines[0].Amount);
        Assert.Equal(9_666.67m, plan.TaxExclusive);
        Assert.Equal(10_000m, plan.Total);
    }

    [Fact]
    public void TheInvoice_IsAGoldLineAtNothing_AndAWorkmanshipLineAtTwenty()
    {
        // 999 TL: 799,20 of gold with no VAT; 199,80 of workmanship — 166,50 and 33,30 VAT on it.
        var plan = Plan(999m);

        Assert.Collection(
            plan.Lines,
            gold =>
            {
                Assert.Equal(InvoiceLineKind.Gold, gold.Kind);
                Assert.Equal("Altın", gold.Name);
                Assert.Equal(799.20m, gold.Amount);
                Assert.Equal(0m, gold.VatPercent);
                Assert.Equal(0m, gold.Vat);
                Assert.Equal(0m, gold.TaxableAmount);
            },
            labor =>
            {
                Assert.Equal(InvoiceLineKind.Labor, labor.Kind);
                Assert.Equal("İşçilik", labor.Name);
                Assert.Equal(166.50m, labor.Amount);
                Assert.Equal(20m, labor.VatPercent);
                Assert.Equal(33.30m, labor.Vat);
                Assert.Equal(166.50m, labor.TaxableAmount);
            }
        );
    }

    [Theory]
    [InlineData(100, 20)]
    [InlineData(0.05, 20)]
    [InlineData(999_999.99, 33.33)]
    [InlineData(1_234.56, 12.5)]
    [InlineData(17.03, 99.99)]
    public void EverySum_ClosesToTheKurus(decimal total, decimal percent)
    {
        var plan = Plan(total, percent);

        Assert.Equal(plan.Total, plan.Lines.Sum(l => l.Amount + l.Vat));
        Assert.Equal(plan.TaxExclusive, plan.Lines.Sum(l => l.Amount));
        Assert.Equal(plan.Vat, plan.Lines.Sum(l => l.Vat));
        Assert.Equal(plan.SpecialBase, plan.Lines.Sum(l => l.TaxableAmount));
        Assert.Equal(plan.LaborGross, plan.SpecialBase + plan.Vat);
        Assert.All(plan.Lines, l => Assert.Equal(decimal.Round(l.Amount, 2), l.Amount));
    }

    [Fact]
    public void AWorkmanshipTooSmallToRound_LeavesTheGoldAlone()
    {
        // 20% of a kuruş rounds to nothing: no workmanship line printed as 0,00.
        var plan = Plan(0.01m);

        var line = Assert.Single(plan.Lines);
        Assert.Equal(InvoiceLineKind.Gold, line.Kind);
        Assert.Equal(0.01m, line.Amount);
    }

    [Fact]
    public void TheProducts_AreKept_ForTheNote()
    {
        var plan = Plan(1_000m, 20m, Item("Yüzük", 2m), Item("Kolye"));

        Assert.Equal(["Yüzük", "Kolye"], plan.Items.Select(i => i.Name));
        Assert.Equal("Yüzük × 2, Kolye × 1", InvoicedItem.Describe(plan.Items));
    }

    [Fact]
    public void NoProducts_NoNote()
    {
        Assert.Null(InvoicedItem.Describe(Plan(500m).Items));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NothingToInvoice_IsRefused(decimal total)
    {
        var result = SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, total, "TRY", 20m, 20m, []);

        Assert.Equal(InvoicingErrors.NothingToInvoice, result.Error);
    }

    [Fact]
    public void AnOrderInAnotherCurrency_IsRefused()
    {
        var result = SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 100m, "USD", 20m, 20m, []);

        Assert.Equal(InvoicingErrors.UnsupportedCurrency("USD").Code, result.Error.Code);
    }

    [Theory]
    [InlineData(0)] // a special base is the workmanship: none, and there is no such invoice
    [InlineData(100)]
    [InlineData(-5)]
    public void AShareThatIsNotAShare_IsRefused(decimal percent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 100m, "TRY", percent, 20m, [])
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SpecialBasePlan.Create(TaxScheme.SilverSpecialBase, 100m, "TRY", percent, 20m, [])
        );
    }

    [Fact]
    public void ExemptGold_AtNoShare_IsTheGoldLineAlone_TheWholeTotalExempt()
    {
        var plan = SpecialBasePlan
            .Create(TaxScheme.GoldExempt, 10_000m, "TRY", 0m, 20m, [Item("Kişiselleştirilebilir takı")])
            .Value;

        var line = Assert.Single(plan.Lines);
        Assert.Equal(
            (InvoiceLineKind.Gold, 10_000m, 0m, 10_000m),
            (line.Kind, line.Amount, line.Vat, line.TaxableAmount)
        );
        Assert.Equal((0m, 0m, 0m), (plan.LaborSharePercent, plan.SpecialBase, plan.Vat));
        Assert.Equal(10_000m, plan.Total);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(-5)]
    public void ExemptGold_RefusesAShareOutsideNoughtToAHundred(decimal percent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SpecialBasePlan.Create(TaxScheme.GoldExempt, 100m, "TRY", percent, 20m, [Item("Takı")])
        );
    }

    [Fact]
    public void Silver_IsTheSameSplit_UnderItsOwnNameAndCode()
    {
        var plan = SpecialBasePlan.Create(TaxScheme.SilverSpecialBase, 999m, "TRY", 20m, 20m, []).Value;

        Assert.Equal(TaxScheme.SilverSpecialBase, plan.Scheme);
        Assert.Equal(
            [(InvoiceLineKind.Silver, "Gümüş", 799.20m), (InvoiceLineKind.Labor, "İşçilik", 166.50m)],
            plan.Lines.Select(l => (l.Kind, l.Name, l.Amount))
        );
        Assert.Equal("808", TaxScheme.SilverSpecialBase.ReasonCode());
        Assert.Equal("805", TaxScheme.GoldSpecialBase.ReasonCode());
        Assert.Null(TaxScheme.Standard.ReasonCode());
    }

    [Fact]
    public void ExemptGold_IsTheSameFigures_UnderTheProductsNameAnd230()
    {
        var exempt = SpecialBasePlan
            .Create(
                TaxScheme.GoldExempt,
                10_000m,
                "TRY",
                20m,
                20m,
                [new InvoicedItem { Name = "Kişiselleştirilebilir takı", Quantity = 1m }]
            )
            .Value;
        var special = SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 10_000m, "TRY", 20m, 20m, []).Value;

        Assert.Equal(
            [
                (InvoiceLineKind.Gold, "Kişiselleştirilebilir takı", 8_000m),
                (InvoiceLineKind.Labor, "Kişiselleştirilebilir takı işçiliği", 1_666.67m),
            ],
            exempt.Lines.Select(l => (l.Kind, l.Name, l.Amount))
        );
        Assert.Equal(special.Lines.Select(l => l.Amount), exempt.Lines.Select(l => l.Amount));
        Assert.Equal((special.Vat, special.Total), (exempt.Vat, exempt.Total));
        Assert.Equal("230", TaxScheme.GoldExempt.ReasonCode());
        Assert.False(TaxScheme.GoldExempt.IsSpecialBase());

        // What differs is the gold's base: outside a special base it has none, exempt it is the 8.000 exempted.
        Assert.Equal([0m, 1_666.67m], special.Lines.Select(l => l.TaxableAmount));
        Assert.Equal([8_000m, 1_666.67m], exempt.Lines.Select(l => l.TaxableAmount));
    }

    [Fact]
    public void ExemptGold_NamesOneProduct_NotNoneAndNotMany()
    {
        Assert.Throws<ArgumentException>(() => SpecialBasePlan.Create(TaxScheme.GoldExempt, 100m, "TRY", 20m, 20m, []));
        Assert.Throws<ArgumentException>(() =>
            SpecialBasePlan.Create(
                TaxScheme.GoldExempt,
                100m,
                "TRY",
                20m,
                20m,
                [new InvoicedItem { Name = "A", Quantity = 1m }, new InvoicedItem { Name = "B", Quantity = 1m }]
            )
        );
    }

    [Fact]
    public void AnotherVatRate_MovesOnlyTheBaseAndTheVat()
    {
        // 10.000 TL, 20% of it workmanship, taxed at 10%: the same 2.000 of workmanship is 1.818,18 and 181,82 of VAT.
        var plan = SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 10_000m, "TRY", 20m, 10m, []).Value;

        Assert.Equal(10m, plan.VatPercent);
        Assert.Equal(2_000m, plan.LaborGross);
        Assert.Equal(1_818.18m, plan.SpecialBase);
        Assert.Equal(181.82m, plan.Vat);
        Assert.Equal([8_000m, 1_818.18m], plan.Lines.Select(l => l.Amount));
        Assert.Equal([0m, 10m], plan.Lines.Select(l => l.VatPercent));
    }

    [Theory]
    [InlineData(1_234.56, 12.5, 1)]
    [InlineData(999_999.99, 33.33, 10)]
    [InlineData(17.03, 99.99, 1)]
    public void EverySum_ClosesToTheKurus_AtEveryRate(decimal total, decimal percent, decimal vatPercent)
    {
        var plan = SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, total, "TRY", percent, vatPercent, []).Value;

        Assert.Equal(plan.Total, plan.Lines.Sum(l => l.Amount + l.Vat));
        Assert.Equal(plan.TaxExclusive, plan.Lines.Sum(l => l.Amount));
        Assert.Equal(plan.LaborGross, plan.SpecialBase + plan.Vat);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(18)]
    [InlineData(-20)]
    public void ARateTheLawDoesNotHave_IsRefused(decimal vatPercent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 100m, "TRY", 20m, vatPercent, [])
        );
    }

    [Fact]
    public void AStandardSale_IsNotASpecialBase()
    {
        Assert.Throws<ArgumentException>(() => SpecialBasePlan.Create(TaxScheme.Standard, 100m, "TRY", 20m, 20m, []));
    }
}
