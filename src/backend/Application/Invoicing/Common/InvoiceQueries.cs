using KuyumSmart.Domain.Invoicing;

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
}
