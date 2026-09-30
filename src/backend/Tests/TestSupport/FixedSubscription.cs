using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>Every shop at one access level — for a test about what a level lets through, not how it is computed.</summary>
internal sealed class FixedSubscription(AccessLevel access, SubscriptionStatus status = SubscriptionStatus.Active)
    : ISubscriptionStatusService
{
    public Task<SubscriptionStatusDto> GetStatusAsync(int tenantId, CancellationToken ct = default) =>
        Task.FromResult(new SubscriptionStatusDto { Status = status, AccessLevel = access });

    public Task InvalidateCacheAsync(int tenantId, CancellationToken ct = default) => Task.CompletedTask;
}
