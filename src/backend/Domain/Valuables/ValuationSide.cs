namespace KuyumSmart.Domain.Valuables;

/// <summary>Which side of the counter a valuation is for.</summary>
/// <remarks>
/// A jeweler quotes two prices for the same metal and the gap is the margin: scrap is bought under
/// its hallmark and sold at or above it, coins are bought below melt and sold above. Nothing here
/// can be priced without knowing which way it is moving.
/// </remarks>
public enum ValuationSide
{
    /// <summary>The tenant is taking the valuable in — buying scrap, accepting coins as payment.</summary>
    Buy = 1,

    /// <summary>The tenant is handing the valuable out — selling coins or bullion over the counter.</summary>
    Sell = 2,
}
