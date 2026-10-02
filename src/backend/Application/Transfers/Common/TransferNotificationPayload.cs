namespace KuyumSmart.Application.Transfers.Common;

// Typed payload shared across Create / Approve / Reject notification events.
// camelCase JSON output is guaranteed by NotificationFanout, which writes every payload the way
// the Angular notification bell reads it.
internal record TransferNotificationPayload(
    int SourceStoreId,
    int TargetStoreId,
    int ProductCount,
    string SourceStoreName,
    string TargetStoreName,
    string ActorName
);
