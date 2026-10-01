using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// Lightweight plan-info DTO (denormalized into other DTOs for the frontend).
/// </summary>
public sealed record PlanInfoDto
{
    public required int PlanId { get; init; }
    public required string PlanName { get; init; }

    /// <summary>The product areas the plan opens, by name.</summary>
    public required IReadOnlyList<TenantModules> EnabledModules { get; init; }

    public required decimal PricePerSeat { get; init; }

    /// <summary>The plan a subscription is on, at the price it pays. Its <see cref="Subscription.Plan"/> must be loaded.</summary>
    public static PlanInfoDto Of(Subscription subscription) =>
        new()
        {
            PlanId = subscription.Plan!.Id,
            PlanName = subscription.Plan.Name,
            EnabledModules = subscription.GetEffectiveModules().Split(),
            PricePerSeat = subscription.GetEffectivePricePerSeat(),
        };
}
