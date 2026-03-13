using MediatR;

namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Event raised after subscription state changes (payment, upgrade, cancellation, etc.).
/// Published post-commit as a best-effort cache invalidation signal.
/// Handlers must remain idempotent and non-critical; use a reliable outbox flow for critical side effects.
/// </summary>
public sealed record SubscriptionStatusChangedEvent(int TenantId) : INotification;
