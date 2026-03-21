namespace KuyumSmart.Domain.Products;

/// <summary>
/// Encapsulates a fixed cost and its denomination currency as an inseparable unit.
/// A monetary amount is meaningless without a currency — this value object enforces that invariant
/// at compile time. Both <see cref="Cost"/> and <see cref="Currency"/> are always present together.
/// </summary>
/// <remarks>
/// Only applicable when <see cref="PricingMode"/> is <see cref="PricingMode.FixedCost"/>.
/// Use <see cref="Product.FixedCostInfo"/> to get or set this; the underlying EF columns
/// (<c>FixedCost</c>, <c>FixedCostCurrency</c>) are the backing store.
/// </remarks>
public sealed record FixedCostInfo(decimal Cost, DisplayCurrency Currency);
