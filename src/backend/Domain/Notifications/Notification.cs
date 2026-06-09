namespace KuyumSmart.Domain.Notifications;

public class Notification : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int RecipientUserId { get; set; }
    public int ReferenceId { get; set; }
    public NotificationType Type { get; set; }
    public string Payload { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
