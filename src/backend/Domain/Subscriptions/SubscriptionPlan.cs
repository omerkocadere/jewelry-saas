namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// A subscription plan template defining which feature modules are enabled and the
/// per-seat price. Plans are admin-managed (SuperAdmin) and shared across tenants.
/// Soft-deactivate by setting <see cref="IsActive"/> to <c>false</c> — existing
/// subscriptions keep their snapshot semantics and continue to work.
/// </summary>
public sealed class SubscriptionPlan : BaseAuditableEntity<int>
{
    /// <summary>Display name (e.g. "Basic", "Pro", "Enterprise", "Premium-RFID").</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Bitmask of enabled feature modules. <see cref="TenantModules.Core"/> is always included for assigned subscriptions.</summary>
    public TenantModules EnabledModules { get; private set; }

    /// <summary>Default monthly price per seat (TRY). Per-tenant flat discounts are applied via <c>Subscription.MonthlyDiscount</c>.</summary>
    public decimal PricePerSeat { get; private set; }

    /// <summary>Default product cap. <c>null</c> = unlimited. Subscriptions may override via <c>ProductLimitOverride</c>.</summary>
    public int? DefaultProductLimit { get; private set; }

    /// <summary>When <c>false</c>, plan cannot be assigned to new subscriptions but existing ones continue to work.</summary>
    public bool IsActive { get; private set; } = true;

    private SubscriptionPlan() { }

    public static SubscriptionPlan Create(
        string name,
        TenantModules enabledModules,
        decimal pricePerSeat,
        int? defaultProductLimit
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegative(pricePerSeat);
        if (defaultProductLimit is < 1)
            throw new ArgumentOutOfRangeException(nameof(defaultProductLimit), "Must be null (unlimited) or >= 1.");

        return new SubscriptionPlan
        {
            Name = name.Trim(),
            EnabledModules = enabledModules | TenantModules.Core,
            PricePerSeat = pricePerSeat,
            DefaultProductLimit = defaultProductLimit,
            IsActive = true,
        };
    }

    public void Update(string name, TenantModules enabledModules, decimal pricePerSeat, int? defaultProductLimit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegative(pricePerSeat);
        if (defaultProductLimit is < 1)
            throw new ArgumentOutOfRangeException(nameof(defaultProductLimit), "Must be null (unlimited) or >= 1.");

        Name = name.Trim();
        EnabledModules = enabledModules | TenantModules.Core;
        PricePerSeat = pricePerSeat;
        DefaultProductLimit = defaultProductLimit;
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
