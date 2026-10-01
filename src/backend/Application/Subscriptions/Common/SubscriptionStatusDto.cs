using System.ComponentModel;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <remarks>
/// Immutable, so the cache hands the subscription gate — every request — and every open price board — every
/// tick — the one copy instead of deserializing one per read.
/// </remarks>
[ImmutableObject(true)]
public sealed record SubscriptionStatusDto
{
    public required SubscriptionStatus Status { get; init; }
    public required AccessLevel AccessLevel { get; init; }

    /// <summary>Active plan info. <c>null</c> when the tenant has no subscription.</summary>
    public PlanInfoDto? Plan { get; init; }
    public int? DaysRemaining { get; init; }
    public bool IsTrial { get; init; }

    /// <summary>True when the tenant has been granted VIP status, bypassing all subscription enforcement.</summary>
    public bool IsVip { get; init; }

    // Methods, not properties: this record is serialized into TenantDto, and neither answer is data.

    /// <summary>The level every gate enforces: VIP lifts each restriction, whatever the subscription says.</summary>
    /// <remarks>
    /// The one reading of the two fields, for SubscriptionStatusMiddleware and for the boards that never pass
    /// through it, so the two cannot drift apart.
    /// </remarks>
    public AccessLevel EffectiveAccessLevel() => IsVip ? AccessLevel.Full : AccessLevel;

    /// <summary>
    /// Whether the shop may still look at its data — fully active, or suspended to read-only. Any other level,
    /// one added later included, reads nothing, as the middleware refuses a level it does not know.
    /// </summary>
    public bool MayRead() => EffectiveAccessLevel() is AccessLevel.Full or AccessLevel.ReadOnly;

    /// <summary>The product areas every module gate opens: all of them for a VIP, else the plan's — none without one.</summary>
    /// <remarks>
    /// The one reading for the endpoint-group gate and for the profile the menu locks its rows by, so the screens and
    /// the wire cannot disagree. VIP lifts each restriction, the plan's modules included — a VIP shop with no plan on
    /// file would otherwise be refused the whole counter.
    /// </remarks>
    public IReadOnlyList<TenantModules> EffectiveModules() => IsVip ? TenantModulesExtensions.All : Plan?.EnabledModules ?? [];
}
