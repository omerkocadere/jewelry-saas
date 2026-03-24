namespace KuyumSmart.Domain.Products;

/// <summary>
/// Determines how a product's selling price is calculated.
/// </summary>
public enum PricingMode
{
    /// <summary>
    /// Price is derived from metal weight, purity coefficient, workmanship, and the live precious-metal gram rate.
    /// Formula: (Workmanship + MetalFineness) × NetWeight × MetalRate × (1 + ProfitMargin%)
    /// Works for any metal (gold, silver, platinum, etc.).
    /// </summary>
    GramBased = 0,

    /// <summary>
    /// Price is derived from a fixed cost basis (maliyet fiyatı) in the tenant's preferred currency,
    /// snapshotted at product creation time. No metal rate or weight fields are used.
    /// Formula: FixedCost × (1 + ProfitMargin%)
    /// </summary>
    FixedCost = 1,
}
