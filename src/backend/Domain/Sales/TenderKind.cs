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
///
/// <para>The numbers are stored and never reused or closed up — see <see cref="ValuableKind"/>.</para>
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

    // 7 was scrap silver, retired with the kind itself. Reserved, not free: stored rows and the
    // deploy check that counts them still read 7 as that tender.

    /// <summary>Silver bullion by weight (gümüş külçe) the customer brought in.</summary>
    SilverBar = 8,
}

/// <summary>Classification helpers for <see cref="TenderKind"/>.</summary>
public static class TenderKindExtensions
{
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
            TenderKind.SilverBar => ValuableKind.SilverBar,
            TenderKind.Cash or TenderKind.CreditCard or TenderKind.BankTransfer => ValuableKind.Cash,
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                "This tender has no substance mapped. Say what it is made of before it can be taken."
            ),
        };

    /// <summary>True for the one tender that can be split over months.</summary>
    /// <remarks>
    /// Ask this when the subject really is instalments. "Is this a card" is
    /// <see cref="SettledByCard"/> — the two happen to agree today, and a caller that means the
    /// second while asking the first reads as though a commission rate had something to do with
    /// months.
    /// </remarks>
    public static bool AllowsInstalments(this TenderKind kind) => kind == TenderKind.CreditCard;

    /// <summary>True for a tender a bank card settles — the one that carries terms of its own.</summary>
    /// <remarks>
    /// Named for the instrument because that is what the question is: whether the line has a
    /// commission, a bearer and a run of months attached to it at all. Four of
    /// <see cref="AllowsInstalments"/>'s call sites meant this and said that.
    /// </remarks>
    public static bool SettledByCard(this TenderKind kind) => kind == TenderKind.CreditCard;

    /// <summary>
    /// True for a tender whose money lands in one of the shop's bank accounts rather than in the
    /// drawer the fiş was rung on.
    /// </summary>
    /// <remarks>
    /// <para>Card as well as havale. A card slip is settled by the acquirer into an account, and
    /// without naming it the shop cannot reconcile a day's POS takings against the statement that
    /// pays for them — "which of my three terminals took the 180 bin" had no answer in the system.</para>
    ///
    /// <para><b>This used to have a twin, <c>MovesTheDrawer</c>, and the twin has gone.</b> It asked
    /// "does the morning count find this", and every caller was really asking "does this touch a
    /// holding the shop measures" — two questions that gave the same answer only while an account was
    /// a name with no balance. Now that one is a vault, a card touches a holding and the old predicate
    /// would have been the wrong half of every place it was used. What is left is this one, which
    /// answers where the money goes: to an account it names, or to the drawer in hand.</para>
    /// </remarks>
    public static bool SettlesAtABank(this TenderKind kind) => kind is TenderKind.CreditCard or TenderKind.BankTransfer;
}
