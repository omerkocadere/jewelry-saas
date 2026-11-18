using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.Common;

/// <summary>Tells a tenant's owners — its TenantAdmins — something, in the bell and live to an open tab.</summary>
/// <remarks>
/// <para><b>Which tenant:</b> the one the caller's scope is — its own request, or the scope a background run opens for
/// the tenant it serves. Its accounts are read through the tenant filter, and the rows are stamped with it on
/// save.</para>
/// <para>The rows are saved here; the push goes out only after they are.</para>
/// </remarks>
public sealed class TenantOwnerNotifier(
    IApplicationDbContext context,
    IUserManager userManager,
    INotificationEventBus bus
)
{
    /// <remarks>A tenant with no owner account has nobody to tell, and nothing is written.</remarks>
    public async Task NotifyAsync(
        NotificationType type,
        int referenceId,
        NotificationPayload payload,
        CancellationToken cancellationToken
    )
    {
        var admins = userManager.GetUserIdsByRoleQueryable(Roles.TenantAdmin);
        var recipients = await context
            .Users.Where(u => admins.Contains(u.Id))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
        if (recipients.Count == 0)
            return;

        var rows = NotificationFanout.Rows(recipients, type, referenceId, payload);
        context.Notifications.AddRange(rows);
        await context.SaveChangesAsync(cancellationToken);

        NotificationFanout.Publish(bus, rows);
    }
}
