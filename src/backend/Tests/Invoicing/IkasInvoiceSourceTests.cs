using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// An ikas order as it is invoiced: figured on its total alone, its lines only naming the products for the invoice's note.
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

    private static WireLine Line(string? name, decimal? quantity) =>
        new("l", quantity, 1_000m, null, name is null ? null : new WireVariant(name, null));

    [Fact]
    public void TheProducts_AreNamedWithTheirQuantities()
    {
        var source = IkasOrderMapper.ToInvoiceSource(Order(10_000m, Line("Yüzük", 2m), Line("Kolye", 1m)));

        Assert.Equal(10_000m, source.TotalFinalPrice);
        Assert.Equal([("Yüzük", 2m), ("Kolye", 1m)], source.Lines.Select(l => (l.Name, l.Quantity)));
    }

    [Fact]
    public void ALineWithoutAQuantityOrAName_IsStillOneProduct() =>
        Assert.Equal(new IkasInvoiceSourceLine("-", 1m), Assert.Single(IkasOrderMapper.ToInvoiceSource(Order(100m, Line(null, null))).Lines));

    [Fact]
    public void TheInvoicesRecordedInIkas_AreCounted() =>
        Assert.Equal(1, IkasOrderMapper.ToInvoiceSource(Order(100m, Line("Küpe", 1m))).InvoiceCount);
}
