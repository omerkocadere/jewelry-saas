using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// A sale with nothing of the special base in it — a watch, an accessory: every piece sold is a line, taxed on all of it.
/// The price on the fiş has the VAT in it, so each line is that price taken apart, and every sum closes to the kuruş.
/// </summary>
public class StandardPlanTests
{
    private static InvoicedItem Item(string name, decimal total, decimal quantity = 1m) =>
        new() { Name = name, Quantity = quantity, Total = total };

    private static StandardPlan Plan(decimal vatPercent, params InvoicedItem[] items) => StandardPlan.Create("TRY", vatPercent, items).Value;

    [Fact]
    public void EveryItemIsALine_AtTheWholeRate()
    {
        // A 12.000 TL watch and a 600 TL strap, VAT in the price: 10.000 + 2.000 and 500 + 100.
        var plan = Plan(20m, Item("Saat", 12_000m), Item("Kordon", 600m));

        Assert.Equal(TaxScheme.Standard, plan.Scheme);
        Assert.Equal((12_600m, 2_100m, 10_500m, 20m), (plan.Total, plan.Vat, plan.TaxExclusive, plan.VatPercent));
        Assert.Collection(
            plan.Lines,
            watch =>
            {
                Assert.Equal((InvoiceLineKind.Goods, "Saat"), (watch.Kind, watch.Name));
                Assert.Equal((10_000m, 20m, 2_000m), (watch.Amount, watch.VatPercent, watch.Vat));
                Assert.Equal(10_000m, watch.TaxableAmount);
            },
            strap => Assert.Equal(("Kordon", 500m, 100m), (strap.Name, strap.Amount, strap.Vat))
        );
    }

    [Theory]
    [InlineData(999.99, 20)]
    [InlineData(0.05, 20)]
    [InlineData(17.03, 10)]
    [InlineData(123_456.78, 1)]
    public void EverySum_ClosesToTheKurus(decimal price, decimal vatPercent)
    {
        var plan = Plan(vatPercent, Item("Saat", price), Item("Kordon", 0.07m), Item("Kutu", 33.33m));

        Assert.Equal(price + 0.07m + 33.33m, plan.Total);
        Assert.Equal(plan.Total, plan.Lines.Sum(l => l.Amount + l.Vat));
        Assert.Equal(plan.TaxExclusive, plan.Lines.Sum(l => l.Amount));
        Assert.Equal(plan.Vat, plan.Lines.Sum(l => l.Vat));
        Assert.All(plan.Lines.Zip(plan.Items), pair => Assert.Equal(pair.Second.Total, pair.First.Amount + pair.First.Vat));
        Assert.All(plan.Lines, l => Assert.Equal(decimal.Round(l.Amount, 2), l.Amount));
    }

    [Fact]
    public void APlanRebuiltFromItsStoredItems_IsTheSame()
    {
        var issued = Plan(10m, Item("Saat", 999.99m), Item("Kordon", 17.03m));

        var rebuilt = StandardPlan.From(issued.VatPercent, issued.Items);

        Assert.Equal((issued.Total, issued.Vat), (rebuilt.Total, rebuilt.Vat));
        Assert.Equal(issued.Lines, rebuilt.Lines);
    }

    /// <summary>
    /// A line goes out as one unit at its price. Two straps for 1.200 sent as one unit of 1.000 named "× 2" would be an
    /// invoice whose quantity and unit price are both wrong — so there is no such line, rather than a line that lies.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(0.5)]
    public void AnItemThatIsNotOnePiece_IsNotALine(decimal quantity) =>
        Assert.Throws<ArgumentException>(() => StandardPlan.Create("TRY", 20m, [Item("Kordon", 1_200m, quantity)]));

    [Fact]
    public void NothingSold_IsNothingToInvoice()
    {
        Assert.Equal(InvoicingErrors.NothingToInvoice, StandardPlan.Create("TRY", 20m, []).Error);
        Assert.Equal(InvoicingErrors.NothingToInvoice, StandardPlan.Create("TRY", 20m, [Item("Saat", 0m)]).Error);
    }

    [Fact]
    public void ASaleInAnotherCurrency_IsRefused() =>
        Assert.Equal(InvoicingErrors.UnsupportedCurrency("USD").Code, StandardPlan.Create("USD", 20m, [Item("Saat", 100m)]).Error.Code);

    [Fact]
    public void AnItemWithoutItsPrice_IsNotALine() =>
        Assert.Throws<ArgumentException>(() => StandardPlan.Create("TRY", 20m, [new InvoicedItem { Name = "Saat", Quantity = 1m }]));

    [Theory]
    [InlineData(0)]
    [InlineData(18)]
    public void ARateTheLawDoesNotHave_IsRefused(decimal vatPercent) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => StandardPlan.Create("TRY", vatPercent, [Item("Saat", 100m)]));
}
