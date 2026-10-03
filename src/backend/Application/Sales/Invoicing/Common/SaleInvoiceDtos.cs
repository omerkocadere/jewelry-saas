using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Sales.Invoicing.Common;

/// <summary>The invoice a fiş would get — figured, not issued — and what the one issuing it may change.</summary>
/// <param name="Mode">The mode it would be issued in: the demo, a test invoice or a real one.</param>
/// <param name="Scheme">How the fiş is taxed, from its kind. Not the issuer's to change.</param>
/// <param name="BuyerName">Who it would be issued to: the fiş's customer, by name. Never their identity number or address.</param>
/// <param name="BuyerIsCompany">Billed to a tax number: an e-Fatura if the company is registered for it, else e-Arşiv.</param>
/// <param name="BuyerIdentified">False for a person with no TCKN on their card: the invoice names GİB's unidentified person.</param>
/// <param name="LaborSharePercent">The share the figures were worked out at. Null where none is known yet, and on a standard invoice.</param>
/// <param name="VatPercent">The rate the figures were worked out at.</param>
/// <param name="DefaultLaborSharePercent">The shop's own share — what the field starts from. Null when it has set none, and on a standard invoice.</param>
/// <param name="DefaultVatPercent">The rate the field starts from.</param>
/// <param name="AllowedVatPercents">The rates the issuer may pick between.</param>
/// <param name="Figures">The invoice's money. Null while a gold or silver fiş has no share to be figured at.</param>
public sealed record SaleInvoicePreviewDto(
    InvoicingMode Mode,
    TaxScheme Scheme,
    string BuyerName,
    bool BuyerIsCompany,
    bool BuyerIdentified,
    decimal? LaborSharePercent,
    decimal VatPercent,
    decimal? DefaultLaborSharePercent,
    decimal DefaultVatPercent,
    IReadOnlyList<decimal> AllowedVatPercents,
    InvoiceFiguresDto? Figures
);

/// <summary>
/// What a screen that shows a sale is told about its invoice in the shop's current mode: whether it has one, and
/// whether this reader may issue it. Absent altogether when there is neither an invoice to show nor one to issue.
/// </summary>
/// <param name="Status">Where the fiş's invoice stands. Null when it has none yet.</param>
/// <param name="Mode">The mode the status is in — a demo's invoice is not shown once the shop invoices through PayFlex.</param>
/// <param name="InvoiceNumber">The invoice's number, once it has one.</param>
/// <param name="CanIssue">
/// This reader may issue it now: the fiş is a plain sale with no invoice, or one that was refused — and the reader is
/// one who issues invoices. Never true for a seller.
/// </param>
public sealed record SaleInvoiceBadgeDto(
    InvoiceStatus? Status,
    InvoicingMode Mode,
    string? InvoiceNumber,
    bool CanIssue
);
