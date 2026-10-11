using KuyumSmart.Application.Notifications.Common;

namespace KuyumSmart.Application.Transfers.Common;

/// <summary>What the bell draws for a product transfer between stores — created, approved or rejected alike.</summary>
/// <remarks>
/// Store names are carried rather than looked up: the bell shows "Source → Target · N ürün · who" on a phone, and each
/// id resolved would be a request to draw one line.
/// </remarks>
/// <param name="ActorName">Who asked for the transfer (created), or who decided it (approved, rejected).</param>
public sealed record TransferNotificationPayload(
    int SourceStoreId,
    int TargetStoreId,
    int ProductCount,
    string SourceStoreName,
    string TargetStoreName,
    string ActorName
) : NotificationPayload;
