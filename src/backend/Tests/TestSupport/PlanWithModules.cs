using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>Every shop on an active plan with exactly these modules — for a test about what a module lets through.</summary>
internal sealed class PlanWithModules(TenantModules modules) : ISubscriptionStatusService
{
    public Task<SubscriptionStatusDto> GetStatusAsync(int tenantId, CancellationToken ct = default) =>
        Task.FromResult(
            new SubscriptionStatusDto
            {
                Status = SubscriptionStatus.Active,
                AccessLevel = AccessLevel.Full,
                Plan = new PlanInfoDto
                {
                    PlanId = 1,
                    PlanName = "Test",
                    EnabledModules = modules,
                    PricePerSeat = 0,
                },
            }
        );

    public Task InvalidateCacheAsync(int tenantId, CancellationToken ct = default) => Task.CompletedTask;
}
