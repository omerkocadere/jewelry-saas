using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Sales.Invoicing.Common;

/// <summary>The invoice a fiş would get — figured, not issued — and what the one issuing it may change.</summary>
/// <param name="Mode">The mode it would be issued in: the demo, a test invoice or a real one.</param>
/// <param name="Scheme">How the fiş is taxed, from its kind. Not the issuer's to change.</param>
/// <param name="BuyerName">Who it would be issued to: the fiş's customer, by name. Never their identity number or address.</param>
/// <param name="MayTakeEInvoice">The buyer is asked about at the issue: an e-Fatura if registered for one, else e-Arşiv.</param>
/// <param name="BuyerIdentified">False for a person with no TCKN on their card: the invoice names GİB's unidentified person.</param>
/// <param name="LaborSharePercent">The share the figures were worked out at. Null where none is known yet, and on a standard invoice.</param>
/// <param name="VatPercent">The rate the figures were worked out at.</param>
/// <param name="DefaultLaborSharePercent">The tenant's own share — what the field starts from. Null when it has set none, and on a standard invoice.</param>
/// <param name="DefaultVatPercent">The rate the field starts from.</param>
/// <param name="AllowedVatPercents">The rates the issuer may pick between.</param>
/// <param name="Figures">The invoice's money. Null while a gold or silver fiş has no share to be figured at.</param>
public sealed record SaleInvoicePreviewDto(
    InvoicingMode Mode,
    TaxScheme Scheme,
    string BuyerName,
    bool MayTakeEInvoice,
    bool BuyerIdentified,
    decimal? LaborSharePercent,
    decimal VatPercent,
    decimal? DefaultLaborSharePercent,
    decimal DefaultVatPercent,
    IReadOnlyList<decimal> AllowedVatPercents,
    InvoiceFiguresDto? Figures
);

/// <summary>
/// A fiş's invoice as it stands, and what the screens that list the fiş now say of it — the answer to every question
/// and command about one fiş's invoice: read, issued, asked after.
/// </summary>
/// <param name="Invoice">The invoice itself: where it stands, its number, its figures.</param>
/// <param name="Badge">
/// The fiş's badge as its lists would read it this moment — the same status, mode and number, and whether this reader
/// may issue it again. The screen behind the invoice dialog redraws the fiş's chip from this, and does not work a badge
/// out of <paramref name="Invoice"/> for itself. Never carries a refusal: that is the fiş's own screen's to say, and it
/// reads the fiş again.
/// </param>
public sealed record SaleInvoiceDto(InvoiceStateDto Invoice, SaleInvoiceBadgeDto Badge);

/// <summary>
/// What a screen that shows a sale is told about its invoice: whether it has one, whether this reader may issue it, and
/// — on the fiş's own screen — why a sale gets none. Absent altogether when there is nothing of the three to say.
/// </summary>
/// <param name="Status">Where the fiş's invoice stands. Null when it has none yet.</param>
/// <param name="Mode">
/// The mode the invoice was issued in — the tenant's own, or live for a real invoice read from any other — and, where
/// there is none yet, the mode one would be issued in.
/// </param>
/// <param name="InvoiceNumber">The invoice's number, once it has one.</param>
/// <param name="CanIssue">
/// This reader may issue it now: the fiş is a plain sale with no invoice, or one that was refused — and the reader is
/// one who issues invoices. Never true for a seller.
/// </param>
/// <param name="Refusal">
/// Why this sale gets no invoice from here, as the refusal's error code: no customer on it, goods taken in exchange,
/// another currency. Told only on the fiş's own screen, and only to one who issues; null everywhere else.
/// </param>
public sealed record SaleInvoiceBadgeDto(
    InvoiceStatus? Status,
    InvoicingMode Mode,
    string? InvoiceNumber,
    bool CanIssue,
    string? Refusal = null
);
