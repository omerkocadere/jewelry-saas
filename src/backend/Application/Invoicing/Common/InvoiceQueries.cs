using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>Which of a sale's invoice rows is its invoice, for a shop in a given mode.</summary>
/// <remarks>
/// <para>A sale has one row per mode, and a shop reads the mode it is in: a demo's invoice, or a test one, is nothing
/// once the shop leaves that mode — it never was an invoice.</para>
/// <para><b>A real one is the sale's invoice in every mode.</b> A live row PayFlex may hold — pending, sent or issued —
/// is a legal document whatever the shop switches to afterwards: every screen shows it, and nothing is issued beside it,
/// in the demo and in test as well. A live attempt PayFlex refused holds nothing there, and counts in live alone.</para>
/// </remarks>
public static class InvoiceQueries
{
    /// <summary>The rows that count for a shop in <paramref name="mode"/>: that mode's own, and any real one that may stand.</summary>
    public static IQueryable<Invoice> StandingIn(this IQueryable<Invoice> invoices, InvoicingMode mode) =>
        invoices.Where(i =>
            i.Mode == mode
            || (
                i.Mode == InvoicingMode.PayFlexLive
                && (
                    i.Status == InvoiceStatus.Pending
                    || i.Status == InvoiceStatus.Sent
                    || i.Status == InvoiceStatus.Issued
                )
            )
        );

    /// <summary>
    /// A sale's real invoice ahead of its other: with <see cref="StandingIn"/> a sale may bring two rows, and the first
    /// is its invoice.
    /// </summary>
    public static IOrderedQueryable<Invoice> RealFirst(this IQueryable<Invoice> invoices) =>
        invoices.OrderByDescending(i => i.Mode == InvoicingMode.PayFlexLive);

    /// <summary>
    /// One shop's invoices that count in <paramref name="mode"/>, a sale's real one ahead of its other — the shop named
    /// outright, and the tenant filter set aside.
    /// </summary>
    /// <remarks>
    /// For whoever looks one sale's invoice up: narrowed to the sale (<see cref="OfSale"/>, <see cref="OfOrder"/>,
    /// <see cref="OfSource"/>), the first row is its invoice. <b>Named, not left to the filter</b>: the automatic run
    /// has no session, and the tenant filter does not narrow a read without one.
    /// </remarks>
    public static IOrderedQueryable<Invoice> OfShop(
        this IQueryable<Invoice> invoices,
        int tenantId,
        InvoicingMode mode
    ) =>
        invoices
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(i => i.TenantId == tenantId)
            .StandingIn(mode)
            .RealFirst();

    /// <summary>The rows of one fiş — one for each mode it was ever invoiced in.</summary>
    public static IQueryable<Invoice> OfSale(this IQueryable<Invoice> invoices, int saleDocumentId) =>
        invoices.Where(i => i.SaleDocumentId == saleDocumentId);

    /// <summary>The rows of one order in a sales channel — one for each mode it was ever invoiced in.</summary>
    public static IQueryable<Invoice> OfOrder(
        this IQueryable<Invoice> invoices,
        MarketplaceChannel channel,
        string orderId
    ) => invoices.Where(i => i.Channel == channel && i.ExternalOrderId == orderId);

    /// <summary>The rows of <paramref name="source"/>, whichever of the two it is.</summary>
    /// <remarks>
    /// The one place a source is turned into the columns that name it — so the issuer, which knows an invoice and not a
    /// sale, never asks which of the two it was handed.
    /// </remarks>
    public static IQueryable<Invoice> OfSource(this IQueryable<Invoice> invoices, InvoiceSource source) =>
        source.SaleDocumentId is { } saleDocumentId
            ? invoices.OfSale(saleDocumentId)
            : invoices.OfOrder(source.Channel!.Value, source.ExternalOrderId!);

    /// <summary>
    /// The rows that count for a shop in <paramref name="mode"/>, one for each sale: a sale that brings two — its demo
    /// or test one and a real one — is its real one alone.
    /// </summary>
    /// <remarks>
    /// For what lists or counts the shop's invoices, where <see cref="RealFirst"/> is for looking one sale's up: the
    /// owner's list would show a sale invoiced in the demo and then for real twice, and the day's figure would count it
    /// twice. The other row is a drawing; the sale already has its invoice.
    /// </remarks>
    public static IQueryable<Invoice> OnePerSaleIn(this IQueryable<Invoice> invoices, InvoicingMode mode)
    {
        var real = invoices.RealThatMayStand();

        return invoices
            .StandingIn(mode)
            .Where(i =>
                i.Mode == InvoicingMode.PayFlexLive
                || !real.Any(r =>
                    r.Channel == i.Channel
                    && r.ExternalOrderId == i.ExternalOrderId
                    && r.SaleDocumentId == i.SaleDocumentId
                )
            );
    }

    /// <summary>
    /// The order invoices <see cref="Invoice.InClosureTab"/> holds: the channel closed the order while its invoice stands
    /// — sent or issued — and the owner has not dealt with it yet.
    /// </summary>
    /// <remarks>
    /// Written out as columns because EF cannot translate the property, and as literals, so the table's filtered index
    /// (<c>IX_Invoices_TenantId_Mode_UnhandledClosures</c>) answers the read.
    /// </remarks>
    public static IQueryable<Invoice> InClosureTab(this IQueryable<Invoice> invoices) =>
        invoices.Where(i =>
            i.ExternalOrderId != null
            && i.ChannelClosure != null
            && i.ClosureHandledAt == null
            && (i.Status == InvoiceStatus.Sent || i.Status == InvoiceStatus.Issued)
        );

    /// <summary>
    /// The real invoices that may stand: live rows PayFlex may hold — the second half of <see cref="StandingIn"/>, on
    /// its own.
    /// </summary>
    /// <remarks>
    /// The three statuses are written out in both, side by side in this file and nowhere else. One expression cannot
    /// serve the two without its tree being built by hand, and a list of statuses handed in instead would reach SQL as
    /// parameters, where the table's filtered indexes are written over the literals.
    /// </remarks>
    private static IQueryable<Invoice> RealThatMayStand(this IQueryable<Invoice> invoices) =>
        invoices.Where(i =>
            i.Mode == InvoicingMode.PayFlexLive
            && (i.Status == InvoiceStatus.Pending || i.Status == InvoiceStatus.Sent || i.Status == InvoiceStatus.Issued)
        );
}
