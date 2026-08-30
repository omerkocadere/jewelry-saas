namespace KuyumSmart.Application.Common;

/// <summary>
/// Bounds shared by every validator that accepts a figure a human typed.
/// </summary>
/// <remarks>
/// Here rather than in each validator because these are one rule with many enforcement points, and a
/// rule spelled out at each point is a rule that drifts: raising it would have moved some fields and
/// left others refusing a value the rest of the app accepts.
/// </remarks>
public static class ValidationLimits
{
    /// <summary>
    /// The largest figure any typed decimal field accepts — prices, costs and weights alike.
    /// </summary>
    /// <remarks>
    /// <para>Not a money-specific bound despite the shape: it is the ceiling of the <c>decimal(18,2)</c>
    /// columns these fields land in, so a gross weight in grams and a sold price in lira are bounded by
    /// the same number for the same reason. Anything larger is a typo or a paste, never a jeweller's
    /// figure.</para>
    ///
    /// <para>The Angular twin is <c>MAX_MONEY_AMOUNT</c> in <c>core/constants/money.constants.ts</c>,
    /// which mirrors this value so a field stops accepting what the server would refuse. Change this
    /// one first.</para>
    /// </remarks>
    public const decimal MaxTypedAmount = 9_999_999.99m;
}
