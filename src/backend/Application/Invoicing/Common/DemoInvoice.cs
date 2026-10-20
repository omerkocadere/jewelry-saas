using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>A demo invoice as it is drawn: what was issued, and the buyer read from where the sale was made just now.</summary>
/// <param name="Source">Where the sale was made: the drawing names an order, or a fiş.</param>
/// <param name="NumberOnInvoice">The sale as the invoice names it: an order by its channel and number, a fiş by its number.</param>
/// <param name="SoldAt">When the order was placed, or the fiş rung up.</param>
/// <param name="Carrier">Who carried an online order's goods; empty for a sale handed over at the counter.</param>
/// <param name="Plan">The figures as they were issued, and what was sold.</param>
public sealed record DemoInvoice(
    string InvoiceNumber,
    DateTimeOffset IssuedAt,
    InvoiceKind Kind,
    InvoiceSourceKind Source,
    string NumberOnInvoice,
    DateTimeOffset SoldAt,
    SellerIdentity Seller,
    ShippingCarrier Carrier,
    InvoiceBuyer Buyer,
    InvoicePlan Plan
)
{
    /// <summary><paramref name="invoice"/> drawn under <paramref name="number"/>, for <paramref name="party"/>.</summary>
    public static DemoInvoice Of(Invoice invoice, string number, DateTimeOffset issuedAt, SaleParty party) =>
        new(
            number,
            issuedAt,
            invoice.Kind,
            invoice.SourceKind,
            invoice.NumberOnInvoice,
            party.SoldAt,
            invoice.Seller,
            invoice.Carrier,
            party.Buyer,
            invoice.Plan
        );
}
