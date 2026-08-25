using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>
/// The running balance of one current account in one settlement unit.
/// </summary>
/// <remarks>
/// <para>A jeweler's ledger runs in more than one register at once — "15.000 TL and 12.4 g of has" is
/// one customer's position. Each register gets its own row; they are never netted against each other,
/// because a gold debt is normally settled in gold.</para>
///
/// <para>Kept as a running total rather than summed from entries on every read: a customer of ten
/// years has thousands of entries, and the balance is read on every list row, every POS lookup and
/// every credit-limit check. <see cref="RowVersion"/> is what makes that safe — two concurrent
/// postings cannot lose one another's update.</para>
/// </remarks>
public sealed class CurrentAccountBalance : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CurrentAccountId { get; private set; }

    public SettlementUnit Unit { get; private set; }

    /// <summary>Positive means the customer owes us. See <see cref="CurrentAccountEntryTypeExtensions"/>.</summary>
    public decimal Balance { get; private set; }

    /// <summary>
    /// SQL Server <c>rowversion</c> optimistic-concurrency token. Two sellers posting to the same
    /// customer at once would otherwise silently lose one of the two movements.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    private CurrentAccountBalance() { }

    public static CurrentAccountBalance Open(int currentAccountId, SettlementUnit unit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(currentAccountId);

        return new CurrentAccountBalance { CurrentAccountId = currentAccountId, Unit = unit };
    }

    /// <summary>Applies <paramref name="entry"/> to the running total.</summary>
    /// <exception cref="InvalidOperationException">
    /// The entry belongs to another account or another unit. Both would corrupt the balance silently —
    /// mixing units most of all, since that is how "20 grams" quietly becomes "20 lira".
    /// </exception>
    public void Post(CurrentAccountEntry entry)
    {
        if (entry.CurrentAccountId != CurrentAccountId)
        {
            throw new InvalidOperationException(
                $"Entry belongs to account {entry.CurrentAccountId}, not {CurrentAccountId}."
            );
        }

        if (entry.Unit != Unit)
            throw new InvalidOperationException($"Cannot post a {entry.Unit} entry to a {Unit} balance.");

        Balance += entry.Amount;
    }
}
