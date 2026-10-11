using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>The invoice an order would get — figured, not issued.</summary>
/// <param name="BuyerIsCompany">Billed to a tax number: an e-Fatura if the company is registered for it, else e-Arşiv.</param>
/// <param name="IsPaid">ikas reports the payment taken. An unpaid order can still be invoiced by hand, with a warning.</param>
public sealed record OrderInvoicePreviewDto(InvoicingMode Mode, bool BuyerIsCompany, bool IsPaid, InvoiceFiguresDto Figures);

/// <summary>An online order left without an invoice: refused by PayFlex, or not invoiceable here.</summary>
/// <param name="OrderId">ikas's id — the drawer opens with it.</param>
/// <param name="ErrorCode">PayFlex's code for a refusal, or ours for an unissuable order.</param>
/// <param name="ErrorMessage">PayFlex's own words for a refusal, identity numbers masked.</param>
/// <param name="Total">What the invoice would have come to. Nothing for an unissuable order, which was never figured.</param>
/// <param name="At">When it was last tried.</param>
public sealed record UnresolvedOrderInvoiceDto(
    int Id,
    string OrderId,
    string OrderNumber,
    InvoiceStatus Status,
    InvoiceOrigin Origin,
    string? ErrorCode,
    string? ErrorMessage,
    decimal Total,
    DateTimeOffset At
);
