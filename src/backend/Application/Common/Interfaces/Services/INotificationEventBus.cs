using System.Threading.Channels;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Payload for a single notification SSE event pushed to a connected user.
/// </summary>
/// <param name="NotificationId">The persisted notification's database ID.</param>
/// <param name="Type">The category of notification (e.g. transfer request created/approved/rejected).</param>
/// <param name="ReferenceId">The ID of the related entity (e.g. TransferRequestId).</param>
/// <param name="Payload">
/// What the bell draws for it, typed — the same object <see cref="NotificationDto.Payload"/> carries for the same row.
/// </param>
/// <param name="Created">Server timestamp the notification was persisted at — lets the frontend
/// render a consistent "time ago" regardless of the client clock.</param>
public sealed record NotificationSseEvent(
    int NotificationId,
    NotificationType Type,
    int ReferenceId,
    NotificationPayload Payload,
    DateTimeOffset Created
);

/// <summary>
/// In-process pub/sub bus that delivers real-time notification events to SSE-connected users.
/// Multiple subscribers per user ID are supported — all active browser tabs receive the event.
///
/// Lifetime: Singleton — lives for the duration of the application.
/// </summary>
public interface INotificationEventBus
{
    /// <summary>Registers a new SSE subscriber for the given user. Multiple subscriptions per user are allowed.</summary>
    ChannelReader<NotificationSseEvent> Subscribe(int userId);

    /// <summary>Removes the specific subscriber channel for the given user (tab-specific).</summary>
    void Unsubscribe(int userId, ChannelReader<NotificationSseEvent> reader);

    /// <summary>Publishes a notification event to all active subscribers for the given user.</summary>
    void Publish(int userId, NotificationSseEvent evt);
}
