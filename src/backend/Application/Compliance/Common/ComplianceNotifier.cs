using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Compliance.Common;

/// <summary>What the bell shows for a review waiting: which one to open. Never a name, a number or the word "list".</summary>
public sealed record ComplianceReviewPayload(int MatchId) : NotificationPayload;

/// <summary>What the bell shows when MASAK could not be reached: since when the list is not confirmed.</summary>
public sealed record ComplianceListUnavailablePayload(DateTimeOffset? LastConfirmedAt) : NotificationPayload;

public sealed class ComplianceNotifier(IApplicationDbContext context, TenantOwnerNotifier owners)
{
    public Task ReviewRequestedAsync(int tenantId, int matchId, CancellationToken cancellationToken) =>
        owners.NotifyAsync(
            tenantId,
            NotificationType.ComplianceReviewRequested,
            matchId,
            new ComplianceReviewPayload(matchId),
            cancellationToken
        );

    /// <summary>Once per outage: while an unread one is in the bell, a second is not written.</summary>
    public async Task ListUnavailableAsync(
        int tenantId,
        DateTimeOffset? lastConfirmedAt,
        CancellationToken cancellationToken
    )
    {
        var unread = await context
            .Notifications.IgnoreQueryFilters([QueryFilters.Tenant])
            .AnyAsync(
                n => n.TenantId == tenantId && n.Type == NotificationType.ComplianceListUnavailable && !n.IsRead,
                cancellationToken
            );
        if (unread)
            return;

        await owners.NotifyAsync(
            tenantId,
            NotificationType.ComplianceListUnavailable,
            0,
            new ComplianceListUnavailablePayload(lastConfirmedAt),
            cancellationToken
        );
    }
}
