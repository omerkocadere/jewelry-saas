using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// How the customer settled — the instrument, not the substance.
/// </summary>
/// <remarks>
/// <para>Separate from <see cref="ValuableKind"/> because a banknote and a card slip are both money
/// and only one of them can be counted at close of day. The tender carries both: this says which
/// button the seller pressed, the <c>ValuableRef</c> columns say what it is made of.</para>
///
/// <para><b>There is no current-account tender.</b> What the customer still owes is the residual —
/// items minus tenders — computed by <see cref="SaleTotals"/>. A line for it would let one document
/// state the same debt twice and still balance.</para>
/// </remarks>
public enum TenderKind
{
    /// <summary>Banknotes over the counter.</summary>
    Cash = 1,

    /// <summary>Bank card, possibly in instalments (taksit).</summary>
    CreditCard = 2,

    /// <summary>Wire or EFT into one of the shop's bank accounts (havale).</summary>
    BankTransfer = 3,

    /// <summary>Scrap gold (hurda) the customer brought in.</summary>
    ScrapGold = 4,

    /// <summary>Minted gold (sarrafiye) the customer brought in.</summary>
    GoldCoin = 5,

    /// <summary>Gold bullion by weight the customer brought in.</summary>
    GoldBar = 6,

    /// <summary>Scrap silver the customer brought in.</summary>
    ScrapSilver = 7,

    /// <summary>Silver bullion by weight (gümüş külçe) the customer brought in.</summary>
    SilverBar = 8,
}

/// <summary>Classification helpers for <see cref="TenderKind"/>.</summary>
public static class TenderKindExtensions
{
    /// <summary>
    /// True when the customer paid with metal rather than money — which is the shop buying.
    /// </summary>
    /// <remarks>
    /// This is what makes a document a purchase or a "karma fiş". Being paid is not the same as
    /// buying: a plain cash sale has tenders too.
    /// </remarks>
    public static bool IsValuable(this TenderKind kind) =>
        kind
            is TenderKind.ScrapGold
                or TenderKind.GoldCoin
                or TenderKind.GoldBar
                or TenderKind.ScrapSilver
                or TenderKind.SilverBar;

    /// <summary>
    /// True when something physical reached the drawer and the morning count will find it.
    /// </summary>
    /// <remarks>
    /// <b>A card or a transfer is real money that is not in the çekmece.</b> Booking either as drawer
    /// cash inflates the expected count by exactly that total, and every count from then on comes up
    /// short with nothing to point at. The day's card and transfer totals come from the documents
    /// instead — see <c>GetSalesSummaryQuery</c>.
    /// </remarks>
    public static bool MovesTheDrawer(this TenderKind kind) => kind != TenderKind.CreditCard && kind != TenderKind.BankTransfer;

    /// <summary>The substance this tender is made of, for the drawer movement and the balance row.</summary>
    public static ValuableKind ToValuableKind(this TenderKind kind) =>
        kind switch
        {
            TenderKind.ScrapGold => ValuableKind.ScrapGold,
            TenderKind.GoldCoin => ValuableKind.GoldCoin,
            TenderKind.GoldBar => ValuableKind.GoldBar,
            TenderKind.ScrapSilver => ValuableKind.ScrapSilver,
            TenderKind.SilverBar => ValuableKind.SilverBar,
            _ => ValuableKind.Cash,
        };

    /// <summary>True for the one tender that can be split over months.</summary>
    public static bool AllowsInstalments(this TenderKind kind) => kind == TenderKind.CreditCard;

    /// <summary>True for the one tender that has to say which of the shop's accounts it landed in.</summary>
    public static bool RequiresBankAccount(this TenderKind kind) => kind == TenderKind.BankTransfer;
}
