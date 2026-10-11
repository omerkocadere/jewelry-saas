namespace KuyumSmart.Domain.CurrentAccounts;

public static class CurrentAccountErrors
{
    public static Error NotFound(int counterpartyId) =>
        Error.NotFound("CurrentAccount.Get.NotFound", "Counterparty {0} has no current account.", counterpartyId);

    public static readonly Error Inactive = Error.Conflict(
        "CurrentAccount.Inactive",
        "This current account is closed and takes no new entries."
    );

    /// <summary>
    /// A cancelled document would put its reversal onto a closed account — one whose card was deleted.
    /// </summary>
    /// <remarks>
    /// A card is deleted only at a zero balance, and the delete closes its account. Taking the document
    /// back now would leave a balance on a card no screen can open, so the cancellation is refused whole.
    /// </remarks>
    public static readonly Error ReversalOntoClosedAccount = Error.Conflict(
        "CurrentAccount.Reversal.AccountClosed",
        "The card this document posted to has been deleted and its current account is closed, so the document can no longer be cancelled."
    );

    /// <summary>
    /// Raised when DbUpdateConcurrencyException is caught — two sellers posted to the same customer
    /// at once and the second lost the race. Retry, do not merge: the balance the caller read is stale.
    /// </summary>
    public static readonly Error BalanceChanged = Error.Conflict(
        "CurrentAccount.Conflict.BalanceChanged",
        "The balance was changed by another operation. Please reload and try again."
    );

    /// <summary>
    /// Only a correction, an opening balance or a counter collection is typed in by hand. A sale or a
    /// purchase is a consequence of a document, and one posted directly would be a debt with nothing
    /// behind it.
    /// </summary>
    public static Error EntryTypeNotPostable(CurrentAccountEntryType entryType) =>
        Error.Validation(
            "CurrentAccount.EntryTypeNotPostable",
            "A {0} entry comes from a document and cannot be posted by hand.",
            entryType
        );

    /// <summary>
    /// A drawer was named on an entry settled in grams of fine metal.
    /// </summary>
    /// <remarks>
    /// <para>A drawer holds 22-karat scrap, çeyrek and bullion; it has no row that means "has gram",
    /// which is a settlement unit and not a thing anyone can hand over. The customer physically brings
    /// 15 g of 22-karat scrap and that settles 13,74 g of a debt — two different facts, and only the
    /// first belongs in a drawer.</para>
    ///
    /// <para>Refused rather than silently ignored: a seller who named a drawer expects the till to
    /// move, and a field that does nothing is how a till comes to disagree with what is in it.</para>
    /// </remarks>
    public static readonly Error VaultNotForMetalUnit = Error.Validation(
        "CurrentAccount.VaultNotForMetalUnit",
        "A vault cannot take an entry settled in fine grams — record the metal itself on a document."
    );

    /// <summary>
    /// A drawer was named on a correction or an opening balance.
    /// </summary>
    /// <remarks>
    /// Nothing physically moved. Both are paper: one fixes a figure, the other records what a customer
    /// walked in owing. A drawer movement behind either would invent money the till never held.
    /// </remarks>
    /// <summary>
    /// A seller at the counter tried to post an opening balance or a correction.
    /// </summary>
    /// <remarks>
    /// The counter takes and pays money against a debt — that is what it is there for. A balance a
    /// customer walked in with, or a correction to one, changes what they owe with no money changing
    /// hands, and that is supervised: the owner or the stock officer posts it.
    /// </remarks>
    public static readonly Error CorrectionIsSupervised = Error.Forbidden(
        "CurrentAccount.CorrectionIsSupervised",
        "Opening balances and corrections are posted by a manager."
    );

    /// <summary>
    /// A seller at the counter tried to post an entry in has or has gümüş grams.
    /// </summary>
    /// <remarks>
    /// The same fact as <see cref="CorrectionIsSupervised"/> seen from the other side. A drawer has no
    /// row for a fine gram (<see cref="VaultNotForMetalUnit"/>), so a has entry typed by hand settles a
    /// debt with nothing arriving anywhere a count can find. The metal a customer brings is recorded on
    /// a fiş; typed here instead, the entry is a correction, and it is supervised like one.
    /// </remarks>
    public static readonly Error MetalEntryIsSupervised = Error.Forbidden(
        "CurrentAccount.MetalEntryIsSupervised",
        "A debt in fine grams is settled on a document, where the metal handed over is recorded. Only a manager posts one by hand."
    );

    public static readonly Error VaultNotForCorrection = Error.Validation(
        "CurrentAccount.VaultNotForCorrection",
        "A correction or opening balance moves no money and cannot name a vault."
    );
}
