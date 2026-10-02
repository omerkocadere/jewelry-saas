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
        SpecialBasePlan.Create(total, "TRY", percent, items).Value;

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
                Assert.Equal(0m, gold.SpecialBase);
            },
            labor =>
            {
                Assert.Equal(InvoiceLineKind.Labor, labor.Kind);
                Assert.Equal("İşçilik", labor.Name);
                Assert.Equal(166.50m, labor.Amount);
                Assert.Equal(20m, labor.VatPercent);
                Assert.Equal(33.30m, labor.Vat);
                Assert.Equal(166.50m, labor.SpecialBase);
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
        Assert.Equal(plan.SpecialBase, plan.Lines.Sum(l => l.SpecialBase));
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
        var result = SpecialBasePlan.Create(total, "TRY", 20m, []);

        Assert.Equal(InvoicingErrors.NothingToInvoice, result.Error);
    }

    [Fact]
    public void AnOrderInAnotherCurrency_IsRefused()
    {
        var result = SpecialBasePlan.Create(100m, "USD", 20m, []);

        Assert.Equal(InvoicingErrors.UnsupportedCurrency("USD").Code, result.Error.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(-5)]
    public void AShareThatIsNotAShare_IsRefused(decimal percent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SpecialBasePlan.Create(100m, "TRY", percent, []));
    }
}
