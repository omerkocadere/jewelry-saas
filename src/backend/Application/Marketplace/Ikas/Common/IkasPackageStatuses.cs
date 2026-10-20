namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>ikas's <c>OrderPackageStatusEnum</c> — the statuses the list may be filtered by.</summary>
public static class IkasPackageStatuses
{
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        "UNFULFILLED",
        "READY_FOR_SHIPMENT",
        "PARTIALLY_READY_FOR_SHIPMENT",
        "FULFILLED",
        "PARTIALLY_FULFILLED",
        "READY_FOR_PICK_UP",
        "DELIVERED",
        "PARTIALLY_DELIVERED",
        "UNABLE_TO_DELIVER",
        "CANCELLED",
        "PARTIALLY_CANCELLED",
        "CANCEL_REQUESTED",
        "CANCEL_REJECTED",
        "REFUNDED",
        "PARTIALLY_REFUNDED",
        "REFUND_REQUESTED",
        "REFUND_REQUEST_ACCEPTED",
        "REFUND_REJECTED",
    };

    /// <summary>
    /// Cancelled or refunded, or on the way to being — an order is not invoiced in any of them. ikas names its order's
    /// own statuses the same, and does not keep the two consistent (a cash-on-delivery order cancelled before delivery
    /// keeps payment WAITING and no <c>cancelledAt</c>), so both are read against this.
    /// </summary>
    public static readonly IReadOnlySet<string> Closed = new HashSet<string>(StringComparer.Ordinal)
    {
        "CANCELLED",
        "PARTIALLY_CANCELLED",
        "CANCEL_REQUESTED",
        "REFUNDED",
        "PARTIALLY_REFUNDED",
        "REFUND_REQUESTED",
        "REFUND_REQUEST_ACCEPTED",
    };

    /// <summary>Those of <see cref="Closed"/> that close only part of the order: the rest of it still wants an invoice.</summary>
    public static readonly IReadOnlySet<string> ClosedInPart = new HashSet<string>(StringComparer.Ordinal)
    {
        "PARTIALLY_CANCELLED",
        "PARTIALLY_REFUNDED",
    };
}
