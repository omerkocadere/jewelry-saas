using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Compliance.Common;

/// <summary>What the bell shows for a review waiting: which one to open. Never a name, a number or the word "list".</summary>
public sealed record ComplianceReviewPayload(int MatchId) : NotificationPayload;

/// <summary>What the bell shows when MASAK could not be reached: since when the list is not confirmed.</summary>
public sealed record ComplianceListUnavailablePayload(DateTimeOffset? LastConfirmedAt) : NotificationPayload;

/// <summary>Tells the owners of the tenant the screening runs for what MASAK needs of them.</summary>
/// <remarks>That tenant is the caller's scope: see <see cref="TenantOwnerNotifier"/>.</remarks>
public sealed class ComplianceNotifier(IApplicationDbContext context, TenantOwnerNotifier owners)
{
    public Task ReviewRequestedAsync(int matchId, CancellationToken cancellationToken) =>
        owners.NotifyAsync(
            NotificationType.ComplianceReviewRequested,
            matchId,
            new ComplianceReviewPayload(matchId),
            cancellationToken
        );

    /// <summary>Once per outage: while an unread one is in the bell, a second is not written.</summary>
    public async Task ListUnavailableAsync(DateTimeOffset? lastConfirmedAt, CancellationToken cancellationToken)
    {
        var unread = await context.Notifications.AnyAsync(
            n => n.Type == NotificationType.ComplianceListUnavailable && !n.IsRead,
            cancellationToken
        );
        if (unread)
            return;

        await owners.NotifyAsync(
            NotificationType.ComplianceListUnavailable,
            0,
            new ComplianceListUnavailablePayload(lastConfirmedAt),
            cancellationToken
        );
    }
}
