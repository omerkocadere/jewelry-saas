using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>A demo invoice as it is drawn: what was issued, and the buyer read from the order just now.</summary>
/// <param name="Plan">The figures as they were issued, and the products named in the note.</param>
public sealed record DemoInvoice(
    string InvoiceNumber,
    DateTimeOffset IssuedAt,
    InvoiceKind Kind,
    string OrderNumber,
    DateTimeOffset OrderedAt,
    SellerIdentity Seller,
    ShippingCarrier Carrier,
    InvoiceBuyer Buyer,
    SpecialBasePlan Plan
);
