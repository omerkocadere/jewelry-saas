namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>What put a movement on a customer's current account.</summary>
public enum CurrentAccountEntryType
{
    /// <summary>Goods went out unpaid for — the customer owes.</summary>
    Sale = 1,

    /// <summary>The tenant took metal or goods in and has not paid for them yet — the tenant owes.</summary>
    Purchase = 2,

    /// <summary>Money or metal came in against a debt.</summary>
    Collection = 3,

    /// <summary>Money or metal went out against what the tenant owed.</summary>
    Payment = 4,

    /// <summary>A correction. Goes either way, so it carries no natural sign.</summary>
    Adjustment = 5,

    /// <summary>The balance carried in when the account was opened. Goes either way.</summary>
    OpeningBalance = 6,
}

/// <summary>The sign convention for the current-account ledger.</summary>
/// <remarks>
/// <para><b>Positive means the customer owes us.</b> One convention, everywhere. A sign flipped in a
/// handler does not fail — it reverses a balance, and the tenant then chases a customer who is owed
/// money or writes off a debt that is real. Nothing downstream can catch it, because a reversed
/// balance is a perfectly valid number.</para>
///
/// <para>So direction is a property of the entry type, not of the caller.
/// <see cref="CurrentAccountEntry.Create"/> refuses an amount that disagrees with it.</para>
/// </remarks>
public static class CurrentAccountEntryTypeExtensions
{
    /// <summary>
    /// <c>+1</c> when the type can only increase what the customer owes, <c>-1</c> when it can only
    /// decrease it, <c>null</c> for the two correction types that genuinely go both ways.
    /// </summary>
    public static int? NaturalSign(this CurrentAccountEntryType type) =>
        type switch
        {
            CurrentAccountEntryType.Sale or CurrentAccountEntryType.Payment => 1,
            CurrentAccountEntryType.Purchase or CurrentAccountEntryType.Collection => -1,
            _ => null,
        };

    /// <summary>
    /// Whether a person may post this type directly, rather than it arriving as the consequence of a
    /// document.
    /// </summary>
    /// <remarks>
    /// Money over the counter, a correction and the balance a customer walked in with are all things
    /// a person knows and the system does not. A sale is not: typed straight onto the ledger it would
    /// be a debt with nothing behind it — nothing to show the customer, and nothing to reverse when
    /// the document is cancelled.
    /// </remarks>
    public static bool IsPostableByHand(this CurrentAccountEntryType type) =>
        type is not (CurrentAccountEntryType.Sale or CurrentAccountEntryType.Purchase);
}
