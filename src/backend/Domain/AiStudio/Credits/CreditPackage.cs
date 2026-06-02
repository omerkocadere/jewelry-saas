namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// A prepaid AI Studio credit package (catalog template). Admin-managed (SuperAdmin) and shared
/// across tenants — not tenant-scoped. Purchasing a package mints a <see cref="CreditLot"/> for the tenant.
/// Soft-deactivate by setting <see cref="IsActive"/> to <c>false</c>: existing lots are unaffected,
/// but the package can no longer be purchased.
/// </summary>
public sealed class CreditPackage : BaseAuditableEntity<int>
{
    /// <summary>Display name (e.g. "Studio Starter"). User-editable; not localized.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Number of credits granted on purchase. 1 credit = 1 variation.</summary>
    public int Credits { get; private set; }

    /// <summary>How long the minted lot remains usable, in days (default 365).</summary>
    public int ValidityDays { get; private set; } = 365;

    /// <summary>Package price in USD.</summary>
    public decimal Price { get; private set; }

    /// <summary>When <c>false</c>, the package cannot be purchased; existing lots keep working.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Effective per-credit price (USD). Computed, never stored.</summary>
    public decimal EffectivePricePerCredit => Credits == 0 ? 0m : decimal.Round(Price / Credits, 4);

    private CreditPackage() { }

    public static CreditPackage Create(string name, int credits, int validityDays, decimal price)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(credits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(validityDays);
        ArgumentOutOfRangeException.ThrowIfNegative(price);

        return new CreditPackage
        {
            Name = name.Trim(),
            Credits = credits,
            ValidityDays = validityDays,
            Price = price,
            IsActive = true,
        };
    }

    public void Update(string name, int credits, int validityDays, decimal price)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(credits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(validityDays);
        ArgumentOutOfRangeException.ThrowIfNegative(price);

        Name = name.Trim();
        Credits = credits;
        ValidityDays = validityDays;
        Price = price;
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
