using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.PriceScreens;

/// <summary>What a line on a price board is: a valuable the counter trades, or the has quote they are all priced off.</summary>
/// <remarks>
/// Its own enum rather than <see cref="ValuableKind"/>: the has line is not a valuable — no drawer holds it,
/// no fiş carries it — and a <see cref="ValuableKind"/> member for it would be a kind every drawer, tender
/// and valuation switch had to refuse.
/// </remarks>
public enum PriceScreenLineKind
{
    /// <summary>Has altın — a gram of fine gold at the shop's own has milyem. See <see cref="TenantPureGoldRate"/>.</summary>
    PureGold,

    Cash,

    GoldCoin,

    ScrapGold,

    GoldBar,

    SilverBar,
}

/// <summary>The keys and kinds of what a board can carry.</summary>
public static class PriceScreenLines
{
    /// <summary>
    /// The has line's key, beside the valuables' own (<c>BAR:24</c>, <c>COIN:3</c>) in a screen's visible list.
    /// </summary>
    public const string PureGoldKey = "PURE:GOLD";

    /// <summary>A valuable's line kind — the same name, one enum over.</summary>
    public static PriceScreenLineKind KindOf(ValuableKind kind) =>
        kind switch
        {
            ValuableKind.Cash => PriceScreenLineKind.Cash,
            ValuableKind.GoldCoin => PriceScreenLineKind.GoldCoin,
            ValuableKind.ScrapGold => PriceScreenLineKind.ScrapGold,
            ValuableKind.GoldBar => PriceScreenLineKind.GoldBar,
            ValuableKind.SilverBar => PriceScreenLineKind.SilverBar,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No board line for this valuable."),
        };
}
