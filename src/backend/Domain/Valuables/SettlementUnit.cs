using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The unit a current-account balance is denominated in — money or fine metal.
/// </summary>
/// <remarks>
/// <para>A jeweler's ledger runs in two registers at once. "15.000 TL and 12.4 g of has" is one
/// customer's position, not two accounts, and a gold debt is normally settled in gold. Folding both
/// registers into one enum lets a balance row, a ledger entry and a statement column share a single
/// shape.</para>
///
/// <para>The three pricing currencies deliberately share their numeric values with
/// <see cref="DisplayCurrency"/>: both are stored as ints and read side by side in reports, so
/// divergent numbering would make a raw-SQL join look right and be wrong. Members past
/// <see cref="EUR"/> have no <see cref="DisplayCurrency"/> counterpart — see
/// <see cref="SettlementUnitExtensions.ToDisplayCurrency"/>.</para>
///
/// <para>Value 5 is deliberately unused: it was a Canadian dollar member nobody at the counter ever
/// takes. Leaving the gap keeps every stored int meaning what it meant.</para>
/// </remarks>
public enum SettlementUnit
{
    TRY = 1,
    USD = 2,
    EUR = 3,

    /// <summary>
    /// Sterling. A balance may be carried and settled in it; <b>it cannot enter a drawer</b>, because
    /// the pricing engine has no rate pair for it and so nothing can say what it is worth in has.
    /// </summary>
    /// <remarks>
    /// Refused where the counter picks it, so the message names the field. See
    /// <see cref="SettlementUnitExtensions.CanBeValuedInHas"/>.
    /// </remarks>
    GBP = 4,

    /// <summary>Grams of fine gold (has altın). The unit a gold debt is carried and settled in.</summary>
    PureGoldGram = 10,

    /// <summary>Grams of fine silver.</summary>
    PureSilverGram = 11,
}

/// <summary>Classification helpers for <see cref="SettlementUnit"/>.</summary>
public static class SettlementUnitExtensions
{
    /// <summary>True for money units — the ones a balance is shown with a currency symbol.</summary>
    public static bool IsCurrency(this SettlementUnit unit) => unit < SettlementUnit.PureGoldGram;

    /// <summary>True for weight units — the ones a balance is shown in grams.</summary>
    public static bool IsMetal(this SettlementUnit unit) => unit >= SettlementUnit.PureGoldGram;

    /// <summary>
    /// The matching <see cref="DisplayCurrency"/>, or <c>null</c> when the pricing engine has no
    /// rate for this unit.
    /// </summary>
    /// <remarks>
    /// Sterling is a unit a balance may be carried in but <c>IExchangeRateService</c> has no pair for,
    /// so its line price has to be typed in — and, because nothing can say what it is worth in has, it
    /// cannot enter a drawer at all (<see cref="CanBeValuedInHas"/>). Returning <c>null</c> is what
    /// forces both, rather than silently pricing sterling as if it were lira.
    /// </remarks>
    public static DisplayCurrency? ToDisplayCurrency(this SettlementUnit unit) =>
        unit switch
        {
            SettlementUnit.TRY => DisplayCurrency.TRY,
            SettlementUnit.USD => DisplayCurrency.USD,
            SettlementUnit.EUR => DisplayCurrency.EUR,
            _ => null,
        };

    /// <summary>
    /// Whether money in this unit can be given a has value at all — and therefore whether it may
    /// <b>enter</b> a drawer.
    /// </summary>
    /// <remarks>
    /// <para>The same question as <see cref="ToDisplayCurrency"/> having an answer, named for what the
    /// drawer needs of it. A drawer is totalled in has on the Kasa screen, and an unquoted money can
    /// never be given a has value, so a drawer holding it could never total — the figure would either
    /// leave the money out in silence or stop being a total. It is a rule about arrivals: a departure
    /// can only take out what is already there.</para>
    ///
    /// <para>Named rather than spelled out per validator, because it is asked at every door money comes
    /// in by — a hand-posted movement, a cari collection, a fiş tender and a new bank account — and one
    /// copy per door is one chance per door for the next door to be opened without it.</para>
    /// </remarks>
    public static bool CanBeValuedInHas(this SettlementUnit unit) => unit.ToDisplayCurrency() is not null;

    /// <summary>The settlement unit a product price in <paramref name="currency"/> settles in.</summary>
    public static SettlementUnit ToSettlementUnit(this DisplayCurrency currency) =>
        (SettlementUnit)(int)currency;
}
