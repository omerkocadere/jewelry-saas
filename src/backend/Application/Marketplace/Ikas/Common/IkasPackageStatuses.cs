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
}
