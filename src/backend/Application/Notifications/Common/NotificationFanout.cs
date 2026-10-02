using System.Text.Json;
using System.Text.Json.Serialization;
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.Common;

/// <summary>
/// One notification to many people: a row for each, sharing one payload, and the live push that follows the rows. One
/// home for the rule every sender has to keep — the push goes only after the write commits.
/// </summary>
public static class NotificationFanout
{
    /// <summary>
    /// The payload as the client reads it: camelCase, and an enum by its name — the API's own wire rule
    /// (<c>JsonExtensions</c>), which the bell's keys are built on. By number, a halt's reason would look up
    /// <c>notification.halt.1</c>.
    /// </summary>
    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>A row for each recipient, the payload serialized once for all of them.</summary>
    /// <param name="tenantId">
    /// The shop, where no session stamps it — the automatic invoicing run. Left out, the tenant interceptor fills it.
    /// </param>
    public static List<Notification> Rows<TPayload>(
        IEnumerable<int> recipientIds,
        NotificationType type,
        int referenceId,
        TPayload payload,
        int? tenantId = null
    )
    {
        var json = JsonSerializer.Serialize(payload, PayloadJson);
        return
        [
            .. recipientIds.Select(userId => new Notification
            {
                TenantId = tenantId ?? 0,
                RecipientUserId = userId,
                Type = type,
                ReferenceId = referenceId,
                Payload = json,
            }),
        ];
    }

    /// <summary>
    /// Pushes saved rows to their recipients' open tabs. <b>Only after the write commits:</b> a tab told of a
    /// notification it cannot then load shows a ghost, and a push inside a retriable transaction rings every phone
    /// again when the execution strategy replays it.
    /// </summary>
    public static void Publish(INotificationEventBus bus, IEnumerable<Notification> rows)
    {
        foreach (var row in rows)
            bus.Publish(row.RecipientUserId, new NotificationSseEvent(row.Id, row.Type, row.ReferenceId, row.Payload, row.Created));
    }
}
