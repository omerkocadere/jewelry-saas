namespace KuyumSmart.Domain.Common;

/// <summary>
/// The display currency preference for a tenant.
/// Prices are calculated directly in the tenant's preferred currency using direct exchange rates
/// (e.g. <c>XAU_USD</c> for gold in USD) — no intermediate TRY conversion.
/// </summary>
public enum DisplayCurrency
{
    /// <summary>Turkish Lira (₺)</summary>
    TRY = 1,

    /// <summary>US Dollar ($)</summary>
    USD = 2,

    /// <summary>Euro (€)</summary>
    EUR = 3,
}
