namespace KuyumSmart.Domain.Vaults;

/// <summary>What put a movement in a drawer's history.</summary>
/// <remarks>
/// A document supplies two of these, not one: whatever the customer handed over arrives as a
/// <see cref="SaleTender"/> and whatever left the drawer as a <see cref="SaleItemOut"/>. That covers a
/// purchase over the counter too — the tenant buying scrap is scrap in and cash out — so a fiş has no
/// separate purchase type to keep in step with it. Goods taken in from a supplier are not a fiş and do
/// have one: <see cref="StockPurchase"/>.
///
/// <para><b>Value 6 is reserved, not free.</b> It was a count adjustment, and a count no longer writes
/// to the drawer — it records what was counted and the difference, and a real shortage is corrected by
/// hand. Nothing stores 6 after the migration, and nothing ever will: reusing it would make the rows
/// written before that change name something they were not, exactly as
/// <see cref="VaultSourceKind.VaultCount"/> keeps its own number.</para>
/// </remarks>
public enum VaultMovementType
{
    /// <summary>What the drawer held when it was first entered into the system.</summary>
    OpeningBalance = 1,

    /// <summary>The customer handed this over as part of a document.</summary>
    SaleTender = 2,

    /// <summary>This left the drawer as part of a document — a coin sold, change, cash paid for scrap.</summary>
    SaleItemOut = 3,

    /// <summary>Arrived from another drawer.</summary>
    TransferIn = 4,

    /// <summary>Left for another drawer.</summary>
    TransferOut = 5,

    // 6 was the count adjustment. Retired, and the number stays reserved — see the remarks above.

    /// <summary>Cash out for something the tenant spent.</summary>
    Expense = 7,

    /// <summary>Value put into the drawer outside any document.</summary>
    Deposit = 8,

    /// <summary>Value taken out of the drawer outside any document.</summary>
    Withdrawal = 9,

    /// <summary>
    /// Undoes a movement a cancelled document, a refused transfer or a hand-typed entry taken back
    /// wrote. Goes either way.
    /// </summary>
    /// <remarks>
    /// A cancellation never deletes: the original stays and this joins it, so the drawer can still be
    /// reconstructed for any moment. Its own type rather than the opposite of the original, because
    /// reversing a tender by writing a <see cref="SaleItemOut"/> would put a sale's worth of metal on
    /// the day's outgoing total that no customer ever took — and returning a refused transfer as a
    /// <see cref="TransferIn"/> would credit the source drawer with receiving value it never sent
    /// anywhere.
    /// </remarks>
    Reversal = 10,

    /// <summary>Goods a supplier handed over by weight, taken in on a stock purchase.</summary>
    /// <remarks>
    /// Its own type rather than a <see cref="SaleTender"/>: a tender is what a customer paid a fiş with,
    /// and the day's takings are read off it. A delivery from a workshop is nobody's payment.
    /// </remarks>
    StockPurchase = 11,

    /// <summary>
    /// Unbarcoded goods that left the drawer because a piece was labelled out of them — the weight is
    /// on the shelf now, as a <c>Product</c>.
    /// </summary>
    Labelled = 12,
}

/// <summary>The sign convention for a drawer's history.</summary>
/// <remarks>
/// <b>Positive means the drawer holds more.</b> One convention, everywhere. Direction is a property of
/// the movement type rather than of the caller, for the same reason it is on the current-account
/// ledger: a flipped sign does not fail, it produces a drawer balance that is a perfectly valid
/// number and wrong — and the next morning's count is the first thing that notices.
/// </remarks>
public static class VaultMovementTypeExtensions
{
    /// <summary>
    /// <c>+1</c> when the type can only add to the drawer, <c>-1</c> when it can only take away,
    /// <c>null</c> for <see cref="VaultMovementType.Reversal"/>, the one that genuinely goes both ways.
    /// </summary>
    public static int? NaturalSign(this VaultMovementType type) =>
        type switch
        {
            VaultMovementType.OpeningBalance
            or VaultMovementType.SaleTender
            or VaultMovementType.TransferIn
            or VaultMovementType.Deposit
            or VaultMovementType.StockPurchase => 1,

            VaultMovementType.SaleItemOut
            or VaultMovementType.TransferOut
            or VaultMovementType.Expense
            or VaultMovementType.Withdrawal
            or VaultMovementType.Labelled => -1,

            _ => null,
        };

    /// <summary>
    /// Whether a person may record this type directly, rather than it arriving as the consequence of a
    /// document or a transfer.
    /// </summary>
    /// <remarks>
    /// The four that are left are the ones only a person knows: what the drawer started with, money put
    /// in, money taken out, and money the tenant spent. A tender typed straight onto a drawer would be value
    /// with no document behind it — nothing to show the customer, and nothing to reverse when the
    /// document is cancelled.
    /// </remarks>
    public static bool IsRecordableByHand(this VaultMovementType type) =>
        type
            is VaultMovementType.OpeningBalance
                or VaultMovementType.Deposit
                or VaultMovementType.Withdrawal
                or VaultMovementType.Expense;
}
