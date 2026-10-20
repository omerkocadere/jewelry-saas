using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Closures;

/// <summary>
/// Whether the channel cancelled or refunded an order, and how much of it — decided from the order's own status, its
/// parcel and its lines.
/// </summary>
/// <remarks>
/// Not from the payment. In the dev store (2026-10-20) a line cancel left the order <c>CREATED</c> and a refund set the
/// payment <c>OVER_PAID</c>, never <c>REFUNDED</c>: the lines are the witness. A request (<c>CANCEL_REQUESTED</c>,
/// <c>REFUND_REQUESTED</c>, a return in transit) is not a closure until ikas settles it, and a rejected one never is.
/// ikas's enum names are compared as they come, ordinally — a constant pattern on a string is.
/// </remarks>
public static class OrderClosureRules
{
    private const string Cancelled = "CANCELLED";
    private const string Refunded = "REFUNDED";
    private const string PartiallyCancelled = "PARTIALLY_CANCELLED";
    private const string PartiallyRefunded = "PARTIALLY_REFUNDED";

    /// <summary>The closure the order shows, or null when nothing of it was cancelled or refunded.</summary>
    public static OrderClosure? Of(IkasOrderClosureSnapshot order)
    {
        var total = order.Lines.Sum(l => l.Quantity);
        var closed = order.Lines.Where(l => IsLineClosed(l.Status)).Sum(l => l.Quantity);

        // Money went back when a line was refunded or the order or its parcel says so; a cancellation alone returns
        // nothing to count.
        var refunded =
            order.Lines.Any(l => l.Status is Refunded)
            || order.Status is Refunded or PartiallyRefunded
            || order.PackageStatus is Refunded or PartiallyRefunded;

        // The parcel counts as the order does: the refusal reads the two alike (OrderInvoiceDraft.IsClosed), and a
        // closure the refusal sees whole must not go unwarned on an invoice issued before it.
        var wholeOrder =
            order.Status is Cancelled or Refunded
            || order.PackageStatus is Cancelled or Refunded
            || order.CancelledAt is not null
            || (total > 0 && closed >= total);
        if (wholeOrder)
            return refunded ? OrderClosure.Refunded : OrderClosure.Cancelled;

        var someOfIt = closed > 0 || IsClosedInPart(order.Status) || IsClosedInPart(order.PackageStatus);
        if (someOfIt)
            return refunded ? OrderClosure.PartiallyRefunded : OrderClosure.PartiallyCancelled;

        return null;
    }

    /// <summary>
    /// The same of an order the automatic run finds on its list — read off the row, so the run passes over an order
    /// closed whole and reads one closed in part, as <see cref="Common.OrderInvoiceDraft.Prepare"/> would refuse it.
    /// </summary>
    public static OrderClosure? Of(IkasOrderChange order) =>
        Of(new IkasOrderClosureSnapshot(order.Id, order.Status, order.PackageStatus, order.CancelledAt, order.Lines));

    /// <summary>
    /// The same of an order read whole to be invoiced — which is refused an invoice whenever this finds anything closed
    /// (<see cref="Common.OrderInvoiceDraft.Prepare"/>).
    /// </summary>
    public static OrderClosure? Of(IkasInvoiceSource order) =>
        Of(
            new IkasOrderClosureSnapshot(
                order.Id,
                order.Status,
                order.PackageStatus,
                order.CancelledAt,
                [.. order.Lines.Select(l => new IkasLineState(l.Status, l.Quantity))]
            )
        );

    /// <summary>An order's or a parcel's status that says part of it was cancelled or refunded, and the rest stands.</summary>
    public static bool IsClosedInPart(string? status) => status is PartiallyCancelled or PartiallyRefunded;

    /// <summary>ikas cancelled or refunded the line.</summary>
    private static bool IsLineClosed(string lineStatus) => lineStatus is Cancelled or Refunded;
}
