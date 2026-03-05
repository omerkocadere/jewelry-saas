namespace KuyumSmart.Domain.Common;

/// <summary>
/// The display currency preference for a tenant.
/// Prices are always calculated internally in TRY, then converted to the tenant's preferred currency.
/// </summary>
public enum DisplayCurrency
{
    /// <summary>Turkish Lira (₺)</summary>
    TRY = 0,

    /// <summary>US Dollar ($)</summary>
    USD = 1,

    /// <summary>Euro (€)</summary>
    EUR = 2,
}
