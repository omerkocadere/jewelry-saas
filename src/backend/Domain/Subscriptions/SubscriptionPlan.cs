namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// A subscription plan template: which feature modules a tenant on it may open, and how many products it may
/// hold. Plans are admin-managed (SuperAdmin) and shared across tenants.
/// Soft-deactivate by setting <see cref="IsActive"/> to <c>false</c> — existing
/// subscriptions keep their snapshot semantics and continue to work.
/// </summary>
/// <remarks>
/// A plan carries no price. Every tenant is on a price of its own, agreed with it and said by the platform as each
/// of its periods is opened (<c>RecordPaymentCommand</c>) — so what a tenant pays is on its periods, never here.
/// </remarks>
public sealed class SubscriptionPlan : BaseAuditableEntity<int>
{
    /// <summary>Display name (e.g. "Basic", "Pro", "Enterprise", "Premium-RFID").</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Bitmask of enabled feature modules — exactly what the tenant gets; <see cref="TenantModules.Core"/> is not implied.</summary>
    public TenantModules EnabledModules { get; private set; }

    /// <summary>Default product cap. <c>null</c> = unlimited. Subscriptions may override via <c>ProductLimitOverride</c>.</summary>
    public int? DefaultProductLimit { get; private set; }

    /// <summary>When <c>false</c>, plan cannot be assigned to new subscriptions but existing ones continue to work.</summary>
    public bool IsActive { get; private set; } = true;

    private SubscriptionPlan() { }

    public static SubscriptionPlan Create(string name, TenantModules enabledModules, int? defaultProductLimit)
    {
        Guard(name, enabledModules, defaultProductLimit);

        return new SubscriptionPlan
        {
            Name = name.Trim(),
            EnabledModules = enabledModules,
            DefaultProductLimit = defaultProductLimit,
            IsActive = true,
        };
    }

    public void Update(string name, TenantModules enabledModules, int? defaultProductLimit)
    {
        Guard(name, enabledModules, defaultProductLimit);

        Name = name.Trim();
        EnabledModules = enabledModules;
        DefaultProductLimit = defaultProductLimit;
    }

    private static void Guard(string name, TenantModules enabledModules, int? defaultProductLimit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (defaultProductLimit is < 1)
            throw new ArgumentOutOfRangeException(nameof(defaultProductLimit), "Must be null (unlimited) or >= 1.");

        // A plan that opens no area is a subscription to an empty app. The validators say so in the tenant's language;
        // this is what holds for every other path in, the seeder's included.
        if (enabledModules == TenantModules.None)
            throw new ArgumentOutOfRangeException(nameof(enabledModules), "A plan opens at least one module.");
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
