using KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// An ikas order as it is invoiced. ikas never says whether a line's <c>finalPrice</c> is one piece or the whole line;
/// each order is read the way that adds up to its total.
/// </summary>
public class IkasInvoiceSourceTests
{
    private static WireOrder Order(decimal total, params WireLine[] lines) =>
        new(
            "o-1",
            "1001",
            1_790_000_000_000,
            null,
            "CREATED",
            "PAID",
            "DELIVERED",
            total,
            total,
            "TRY",
            null,
            null,
            null,
            null,
            null,
            lines,
            null,
            null,
            null,
            null,
            [new WireInvoice("inv-1", "MRY2026000000012", "INDIVIDUAL", null, true, "Faturam")]
        );

    private static WireLine Line(string name, decimal quantity, decimal? finalPrice, decimal price = 0m) =>
        new("l", quantity, price, null, finalPrice, new WireVariant(name, null));

    [Fact]
    public void AFinalPriceForTheWholeLine_IsTakenAsItIs()
    {
        // Two rings at 3.000 each, finalPrice 6.000 for the line: the lines add up to the order as given.
        var source = IkasOrderMapper.ToInvoiceSource(Order(10_000m, Line("Yüzük", 2m, 6_000m), Line("Kolye", 1m, 4_000m)));

        Assert.Equal([6_000m, 4_000m], source.Lines.Select(l => l.Amount));
        Assert.Equal([2m, 1m], source.Lines.Select(l => l.Quantity));
    }

    [Fact]
    public void AFinalPriceForOnePiece_IsTakenTimesTheQuantity()
    {
        // Two rings at 3.000 each, finalPrice 3.000: only times the quantity do the lines add up to the order.
        var source = IkasOrderMapper.ToInvoiceSource(Order(10_000m, Line("Yüzük", 2m, 3_000m), Line("Kolye", 1m, 4_000m)));

        Assert.Equal([6_000m, 4_000m], source.Lines.Select(l => l.Amount));
    }

    [Fact]
    public void WithoutAFinalPrice_TheSalePriceStandsIn()
    {
        var source = IkasOrderMapper.ToInvoiceSource(Order(1_500m, Line("Küpe", 1m, finalPrice: null, price: 1_500m)));

        Assert.Equal(1_500m, Assert.Single(source.Lines).Amount);
    }

    [Fact]
    public void TheInvoicesRecordedInIkas_AreCounted() =>
        Assert.Equal(1, IkasOrderMapper.ToInvoiceSource(Order(100m, Line("Küpe", 1m, 100m))).InvoiceCount);
}
