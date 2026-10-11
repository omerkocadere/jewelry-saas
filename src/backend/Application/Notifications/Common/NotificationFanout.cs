using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.Common;

/// <summary>
/// One notification to many people: a row for each, sharing one payload, and the live push that follows the rows. One
/// home for the rule every sender has to keep — the push goes only after the write commits.
/// </summary>
public static class NotificationFanout
{
    /// <summary>A row for each recipient, the payload written once for all of them.</summary>
    /// <param name="payload">
    /// What the bell draws for it — the shape <paramref name="type"/> carries (<see cref="NotificationPayloads.ShapeOf"/>).
    /// </param>
    /// <param name="tenantId">
    /// The shop, where no session stamps it — the automatic invoicing run. Left out, the tenant interceptor fills it.
    /// </param>
    public static List<Notification> Rows(
        IEnumerable<int> recipientIds,
        NotificationType type,
        int referenceId,
        NotificationPayload payload,
        int? tenantId = null
    )
    {
        var stored = NotificationPayloads.Write(type, payload);
        return
        [
            .. recipientIds.Select(userId => new Notification
            {
                TenantId = tenantId ?? 0,
                RecipientUserId = userId,
                Type = type,
                ReferenceId = referenceId,
                Payload = stored,
            }),
        ];
    }

    /// <summary>
    /// Pushes saved rows to their recipients' open tabs. <b>Only after the write commits:</b> a tab told of a
    /// notification it cannot then load shows a ghost, and a push inside a retriable transaction rings every phone
    /// again when the execution strategy replays it.
    /// </summary>
    /// <remarks>
    /// The payload goes out as the row keeps it, read the way the bell's own list reads it
    /// (<see cref="NotificationPayloads.Read"/>): a tab that hears of a notification live and one that loads it a
    /// minute later are handed the same object.
    /// </remarks>
    public static void Publish(INotificationEventBus bus, IEnumerable<Notification> rows)
    {
        foreach (var row in rows)
        {
            bus.Publish(
                row.RecipientUserId,
                new NotificationSseEvent(
                    row.Id,
                    row.Type,
                    row.ReferenceId,
                    NotificationPayloads.Read(row.Type, row.Payload),
                    row.Created
                )
            );
        }
    }
}
