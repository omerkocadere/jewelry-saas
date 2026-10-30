using System.Collections.Frozen;
using KuyumSmart.Domain.Products;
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
    /// <summary>Has altın — a gram of fine gold at the tenant's own has milyem. See <see cref="TenantPureGoldRate"/>.</summary>
    PureGold,

    Cash,

    GoldCoin,

    Gold,

    SilverBar,
}

/// <summary>The keys and kinds of what a board can carry.</summary>
public static class PriceScreenLines
{
    /// <summary>
    /// The has line's key, beside the valuables' own (<c>GOLD:24</c>, <c>COIN:3</c>) in a screen's visible list.
    /// </summary>
    public const string PureGoldKey = "PURE:GOLD";

    /// <summary>
    /// The karats a new screen shows, and the tenant's own board: gram altın, 22 ayar and 14 ayar. Any other
    /// karat is one tick away on a screen's edit list, and priced at the counter whether a board shows it or not.
    /// </summary>
    public static readonly FrozenSet<Karat> DefaultGoldKarats = FrozenSet.Create(
        KaratFineness.GramGoldKarat,
        Karat.Karat22,
        Karat.Karat14
    );

    /// <summary>
    /// The mintages a board does not carry — Reşat and Hamit, which change hands rarely and by name. Every
    /// other coin of the catalog is on the board: çeyrek, yarım, tam, ata, gremse and beşibirlik, eski and
    /// yeni.
    /// </summary>
    /// <remarks>
    /// The counter still trades them: this is what a <i>board</i> is read for, not what a tenant may take in.
    /// </remarks>
    public static readonly FrozenSet<string> CoinsOffTheBoard = FrozenSet.Create(
        StringComparer.Ordinal,
        GoldCoinCatalog.Resat,
        GoldCoinCatalog.Hamit
    );

    /// <summary>A valuable's line kind — the same name, one enum over.</summary>
    public static PriceScreenLineKind KindOf(ValuableKind kind) =>
        kind switch
        {
            ValuableKind.Cash => PriceScreenLineKind.Cash,
            ValuableKind.GoldCoin => PriceScreenLineKind.GoldCoin,
            ValuableKind.Gold => PriceScreenLineKind.Gold,
            ValuableKind.SilverBar => PriceScreenLineKind.SilverBar,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No board line for this valuable."),
        };
}
