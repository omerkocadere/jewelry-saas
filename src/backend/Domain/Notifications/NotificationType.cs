namespace KuyumSmart.Domain.Notifications;

/// <remarks>
/// Stored as its int value, so members are only ever appended — renumbering would silently retitle
/// every notification already in the table.
/// </remarks>
public enum NotificationType
{
    TransferRequestCreated,
    TransferRequestApproved,
    TransferRequestRejected,

    /// <summary>Value left a drawer and is waiting for the receiving side to accept it.</summary>
    VaultTransferCreated,

    VaultTransferApproved,

    VaultTransferRejected,

    /// <summary>The automatic run could not invoice an online order — refused by PayFlex, or not invoiceable here.</summary>
    OrderNotInvoiced,

    /// <summary>The automatic run stopped for the tenant: its PayFlex account, its ikas connection or its settings.</summary>
    AutoInvoicingHalted,

    /// <summary>The sending side took a pending transfer back; the value is in the source drawer again.</summary>
    VaultTransferCancelled,

    /// <summary>A card matched the freeze list and waits for the owner. Owners only; the text names no list.</summary>
    ComplianceReviewRequested,

    /// <summary>MASAK could not be reached; sales went on against the last list held.</summary>
    ComplianceListUnavailable,

    /// <summary>
    /// ikas cancelled or refunded an order, all or part of it, whose invoice already stands at PayFlex. Told once for
    /// each closure; nothing is done to the invoice.
    /// </summary>
    InvoicedOrderClosed,
}
