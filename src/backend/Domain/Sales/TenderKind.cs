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
    /// <remarks>
    /// <b>Total on purpose — the money arms are spelled out, not defaulted.</b> This was
    /// <c>_ =&gt; ValuableKind.Cash</c>, which meant a metal tender added to the enum mapped itself to
    /// banknotes: the dialog would ask which currency a silver ingot was in and the metal would land
    /// in the wrong drawer, with nothing failing to compile and nothing failing at runtime. The
    /// Angular twin (<c>TENDER_SUBSTANCE</c> in <c>sale-draft.ts</c>) was rewritten as a total record
    /// after exactly that; this is the same fix on this side of the wire.
    /// </remarks>
    public static ValuableKind ToValuableKind(this TenderKind kind) =>
        kind switch
        {
            TenderKind.ScrapGold => ValuableKind.ScrapGold,
            TenderKind.GoldCoin => ValuableKind.GoldCoin,
            TenderKind.GoldBar => ValuableKind.GoldBar,
            TenderKind.ScrapSilver => ValuableKind.ScrapSilver,
            TenderKind.SilverBar => ValuableKind.SilverBar,
            TenderKind.Cash or TenderKind.CreditCard or TenderKind.BankTransfer => ValuableKind.Cash,
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                "This tender has no substance mapped. Say what it is made of before it can be taken."
            ),
        };

    /// <summary>True for the one tender that can be split over months.</summary>
    public static bool AllowsInstalments(this TenderKind kind) => kind == TenderKind.CreditCard;

    /// <summary>True for a tender whose money reaches one of the shop's accounts rather than the drawer.</summary>
    /// <remarks>
    /// <para>Card as well as havale. A card slip is settled by the acquirer into an account, and
    /// without naming it the shop cannot reconcile a day's POS takings against the statement that
    /// pays for them — "which of my three terminals took the 180 bin" had no answer in the system.
    /// The column and its foreign key were always there; only the question was missing.</para>
    ///
    /// <para>This is the exact complement of <see cref="MovesTheDrawer"/> today, and that is not a
    /// coincidence: money either arrives over the counter or it arrives at a bank. It is written out
    /// rather than derived from it, so a tender that is one day neither has to say so itself.</para>
    /// </remarks>
    public static bool RequiresBankAccount(this TenderKind kind) =>
        kind is TenderKind.CreditCard or TenderKind.BankTransfer;
}
