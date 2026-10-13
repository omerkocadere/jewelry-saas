using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.Common;

/// <summary>Tells a shop's owners — its TenantAdmins — something, in the bell and live to an open tab.</summary>
/// <remarks>For senders with no session (a background run) as much as for ones with: the shop is named and its users are
/// read past the tenant filter. The rows are saved here; the push goes out only after they are.</remarks>
public sealed class TenantOwnerNotifier(
    IApplicationDbContext context,
    IUserManager userManager,
    INotificationEventBus bus
)
{
    /// <remarks>A shop with no owner account has nobody to tell, and nothing is written.</remarks>
    public async Task NotifyAsync(
        int tenantId,
        NotificationType type,
        int referenceId,
        NotificationPayload payload,
        CancellationToken cancellationToken
    )
    {
        var admins = userManager.GetUserIdsByRoleQueryable(Roles.TenantAdmin);
        var recipients = await context
            .Users.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(u => u.TenantId == tenantId && admins.Contains(u.Id))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
        if (recipients.Count == 0)
            return;

        var rows = NotificationFanout.Rows(recipients, type, referenceId, payload, tenantId);
        context.Notifications.AddRange(rows);
        await context.SaveChangesAsync(cancellationToken);

        NotificationFanout.Publish(bus, rows);
    }
}
