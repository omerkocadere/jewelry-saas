using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.SubscriptionPlans.Common;

public sealed record SubscriptionPlanDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }

    /// <summary>The modules the plan opens, one name each.</summary>
    public required IReadOnlyList<TenantModules> EnabledModules { get; init; }

    public required decimal PricePerSeat { get; init; }
    public int? DefaultProductLimit { get; init; }
    public required bool IsActive { get; init; }
}
