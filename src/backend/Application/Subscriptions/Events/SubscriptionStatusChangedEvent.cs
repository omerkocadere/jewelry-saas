namespace KuyumSmart.Application.Subscriptions.Events;

/// <summary>
/// Event raised when subscription status changes (payment, upgrade, cancellation, etc.)
/// Used to invalidate subscription status cache
/// </summary>
public sealed record SubscriptionStatusChangedEvent(int TenantId) : INotification;
