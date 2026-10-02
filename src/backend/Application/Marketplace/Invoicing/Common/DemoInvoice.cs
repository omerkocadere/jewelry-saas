using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>A demo invoice as it is drawn: what was issued, and the buyer read from the order just now.</summary>
public sealed record DemoInvoice(
    string InvoiceNumber,
    DateTimeOffset IssuedAt,
    InvoiceKind Kind,
    string OrderNumber,
    DateTimeOffset OrderedAt,
    SellerIdentity Seller,
    ShippingCarrier Carrier,
    InvoiceBuyer Buyer,
    IReadOnlyList<OrderInvoiceLine> Lines,
    IReadOnlyList<InvoicedItem> Items,
    decimal Total,
    decimal LaborSharePercent,
    decimal SpecialBase,
    decimal Vat
);
