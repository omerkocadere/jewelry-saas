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
}
