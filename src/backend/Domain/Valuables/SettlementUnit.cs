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
    /// the pricing engine has no rate pair for it and so nothing can say what it cost in has.
    /// </summary>
    /// <remarks>
    /// It used to say "accepted at the counter", and it was — a sterling deposit went in unstamped and
    /// succeeded. That is the hole this module closed: one arrival the drawer cannot cost makes
    /// <c>CarryingUnitCost</c> refuse for that valuable for good, and every later payout out of it
    /// books no kâr. Refused at the validator now, where the counter can read why, rather than by a
    /// 409 from the drawer with nothing on screen to fix. See <see cref="SettlementUnitExtensions.CanBeSealedInHas"/>.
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
    /// so its line price has to be typed in — and, because nothing can say what it cost in has, it
    /// cannot enter a drawer at all (<see cref="CanBeSealedInHas"/>). Returning <c>null</c> is what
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
    /// Whether a valuable priced in this unit can be sealed at a has gram rate — and therefore whether
    /// it may <b>enter</b> a drawer at all.
    /// </summary>
    /// <remarks>
    /// <para>The same question as <see cref="ToDisplayCurrency"/> having an answer, named for what the
    /// drawer does with it. It is asked of a movement's <i>valuation</i> currency, and it is a rule
    /// about arrivals only: something leaving is relieved at an average the drawer already holds, in
    /// has, and needs no rate.</para>
    ///
    /// <para>Named rather than spelled out per validator, because it is asked in three places — a
    /// hand-posted movement, a cari collection, and a fiş tender — and three copies of one rule is
    /// three chances for the fourth door to be opened without it.</para>
    /// </remarks>
    public static bool CanBeSealedInHas(this SettlementUnit unit) => unit.ToDisplayCurrency() is not null;

    /// <summary>The settlement unit a product price in <paramref name="currency"/> settles in.</summary>
    public static SettlementUnit ToSettlementUnit(this DisplayCurrency currency) =>
        (SettlementUnit)(int)currency;
}
