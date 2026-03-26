namespace KuyumSmart.Domain.Common;

/// <summary>
/// The display currency preference for a tenant.
/// Prices are always calculated internally in TRY, then converted to the tenant's preferred currency.
/// <para>
/// <see cref="None"/> (0) is a sentinel value meaning "not applicable" — used on GramBased products
/// where no fixed-cost currency exists. All real currencies start at 1.
/// </para>
/// </summary>
public enum DisplayCurrency
{
    /// <summary>Sentinel — no currency (GramBased products). Not a selectable currency.</summary>
    None = 0,

    /// <summary>Turkish Lira (₺)</summary>
    TRY = 1,

    /// <summary>US Dollar ($)</summary>
    USD = 2,

    /// <summary>Euro (€)</summary>
    EUR = 3,
}
