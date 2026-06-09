namespace KuyumSmart.Domain.Notifications;

public static class NotificationErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("Notification.NotFound", "Notification with ID {0} was not found.", id);
}
