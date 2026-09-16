namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// What one leg of a fiş is worth in fine metal — or the fact that nothing can say.
/// </summary>
/// <param name="Fine">
/// Grams of the fiş's own metal, rounded to three decimals. <c>null</c> when the leg cannot be
/// valued at all: sterling, a coin the catalog does not carry, or a currency the feed has no has rate
/// for.
/// </param>
/// <remarks>
/// <para><b>Unvalued is null, and it has to travel.</b> A fiş's profit is the difference between what
/// came in and what went out, so one leg nobody can price makes the whole difference meaningless —
/// not smaller by that leg, meaningless. Zero would quietly report a customer's 200 sterling as
/// having been given away. Every fold over these legs therefore has to answer "and if one of them is
/// null", which a bare <c>decimal</c> would never have asked.</para>
///
/// <para>Which metal the grams are is not in here: it is the fiş's, decided once for the document and
/// passed into every valuation on it. A unit per leg would let one document add gold to silver.</para>
/// </remarks>
public readonly record struct LegValuation(decimal? Fine)
{
    /// <summary>Nothing can say what this leg is worth.</summary>
    public static LegValuation Unvalued => default;

    /// <summary>True when <see cref="Fine"/> holds a figure the caller may add up.</summary>
    public bool IsValued => Fine is not null;
}
