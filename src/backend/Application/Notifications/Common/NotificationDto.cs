using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.Common;

/// <summary>One notification as the bell lists it.</summary>
/// <param name="ReferenceId">The record it is about — a transfer's id, an invoice's — whichever <paramref name="Type"/> names.</param>
/// <param name="Payload">
/// What the bell draws for it and where a tap leads, typed: the shape <paramref name="Type"/> carries, told apart by its
/// <c>kind</c> (<see cref="NotificationPayload"/>).
/// </param>
public record NotificationDto(
    int Id,
    NotificationType Type,
    int ReferenceId,
    NotificationPayload Payload,
    bool IsRead,
    DateTimeOffset Created
);
