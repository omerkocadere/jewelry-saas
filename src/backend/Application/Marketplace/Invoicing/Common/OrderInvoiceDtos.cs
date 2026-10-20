using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>The invoice an order would get — figured, not issued.</summary>
/// <param name="MayTakeEInvoice">The buyer is asked about at the issue: an e-Fatura if registered for one, else e-Arşiv.</param>
/// <param name="IsPaid">ikas reports the payment taken. An unpaid order can still be invoiced by hand, with a warning.</param>
public sealed record OrderInvoicePreviewDto(
    InvoicingMode Mode,
    bool MayTakeEInvoice,
    bool IsPaid,
    InvoiceFiguresDto Figures
);

/// <summary>An online order left without an invoice: refused by PayFlex, or not invoiceable here.</summary>
/// <param name="OrderId">ikas's id — the drawer opens with it.</param>
/// <param name="ErrorCode">Why it has no invoice, as KuyumSmart files it (<see cref="InvoiceStateDto.ErrorCode"/>).</param>
/// <param name="ErrorMessage">PayFlex's own words for a refusal, identity numbers masked.</param>
/// <param name="Closure">What ikas cancelled or refunded of the order since, if anything — only ever part of it, as an order
/// closed whole needs no invoice and is not listed. The part that stands is invoiced elsewhere, never from here.</param>
/// <param name="Total">What the invoice would have come to. Nothing for an unissuable order, which was never figured.</param>
/// <param name="At">When it was last tried — the date the list is filtered and ordered by.</param>
public sealed record UnresolvedOrderInvoiceDto(
    int Id,
    string OrderId,
    string OrderNumber,
    InvoiceStatus Status,
    InvoiceOrigin Origin,
    string? ErrorCode,
    string? ErrorMessage,
    OrderClosure? Closure,
    decimal Total,
    DateTimeOffset At
);

/// <summary>An online order ikas cancelled or refunded after its invoice was sent — the owner still answers for the invoice.</summary>
/// <param name="OrderId">ikas's id — the drawer opens with it.</param>
/// <param name="Status">Sent (still being delivered) or Issued.</param>
/// <param name="InvoiceNumber">The invoice's number, once PayFlex has given it.</param>
/// <param name="Closure">What ikas says became of the order, all of it or part.</param>
/// <param name="NoticedAt">When the closure was noticed here — the one recorded now.</param>
/// <param name="Total">What the invoice came to.</param>
public sealed record ClosedOrderInvoiceDto(
    int Id,
    string OrderId,
    string OrderNumber,
    InvoiceStatus Status,
    string? InvoiceNumber,
    OrderClosure Closure,
    DateTimeOffset NoticedAt,
    decimal Total
);
