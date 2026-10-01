using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Every shop at one access level — for a test about what a level lets through, not how it is computed — and, given
/// <paramref name="modules"/>, on a plan with exactly those modules, for a test about what a module lets through.
/// <paramref name="isVip"/> flags the shop VIP, which lifts what the level and the plan would restrict.
/// </summary>
internal sealed class FixedSubscription(
    AccessLevel access,
    SubscriptionStatus status = SubscriptionStatus.Active,
    TenantModules? modules = null,
    bool isVip = false
) : ISubscriptionStatusService
{
    public Task<SubscriptionStatusDto> GetStatusAsync(int tenantId, CancellationToken ct = default) =>
        Task.FromResult(
            new SubscriptionStatusDto
            {
                Status = status,
                AccessLevel = access,
                Plan = modules is { } enabled
                    ? new PlanInfoDto
                    {
                        PlanId = 1,
                        PlanName = "Test",
                        EnabledModules = enabled.Split(),
                        PricePerSeat = 0,
                    }
                    : null,
                IsVip = isVip,
            }
        );

    public Task InvalidateCacheAsync(int tenantId, CancellationToken ct = default) => Task.CompletedTask;
}
