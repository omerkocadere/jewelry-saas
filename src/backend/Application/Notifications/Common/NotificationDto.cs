using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.Common;

public record NotificationDto(int Id, NotificationType Type, string Payload, bool IsRead, DateTimeOffset Created);
