namespace KuyumSmart.Application.Transfers.Common;

// Typed payload shared across Create / Approve / Reject notification events.
// camelCase JSON output is guaranteed by JsonDefaults.Web (JsonSerializerDefaults.Web),
// which matches what the Angular notification bell expects.
internal record TransferNotificationPayload(
    int SourceStoreId,
    int TargetStoreId,
    int ProductCount,
    string SourceStoreName,
    string TargetStoreName,
    string ActorName
);
