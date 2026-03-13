namespace KuyumSmart.Application.Common.Interfaces.Subscriptions;

/// <summary>
/// Publishes the post-commit best-effort notification that subscription-derived read state changed.
/// </summary>
public interface ISubscriptionStatusChangeNotifier
{
    Task NotifyChangedAsync(int tenantId);
}
