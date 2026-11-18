using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>
/// A customer's running account (cari hesap) — their standing position with the tenant.
/// </summary>
/// <remarks>
/// <para>Opened automatically with the customer, one to one. It exists as its own aggregate rather
/// than as columns on <see cref="Counterparty"/> because it owns things a contact card does not: a set
/// of balances in different units, an immutable ledger behind them, and the tenant's risk limit on
/// this particular customer.</para>
///
/// <para>Balances are never netted across units — see <see cref="CurrentAccountBalance"/>.</para>
/// </remarks>
public sealed class CurrentAccount : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; private set; }

    public Counterparty? Counterparty { get; set; }

    /// <summary>
    /// Most the customer may owe before the tenant flags them as over the line. <c>null</c> — the
    /// default — means no ceiling.
    /// </summary>
    /// <remarks>
    /// Advisory, deliberately: the balances list badges the accounts past it, and nothing blocks a
    /// sale over it — the jeweler at the counter knows things the limit does not.
    /// </remarks>
    public decimal? CreditLimit { get; private set; }

    /// <summary>
    /// Unit <see cref="CreditLimit"/> is expressed in. A limit in lira says nothing about gold.
    /// </summary>
    public SettlementUnit? CreditLimitUnit { get; private set; }

    /// <summary>Closed accounts keep their history but take no new entries.</summary>
    public bool IsActive { get; private set; }

    public ICollection<CurrentAccountBalance> Balances { get; private set; } = [];

    public ICollection<CurrentAccountEntry> Entries { get; private set; } = [];

    private CurrentAccount() { }

    public static CurrentAccount Open(int counterpartyId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(counterpartyId);

        return new CurrentAccount { CounterpartyId = counterpartyId, IsActive = true };
    }

    /// <summary>Sets or clears the risk limit. Pass <c>null</c> for both to remove it.</summary>
    /// <exception cref="ArgumentNullException">
    /// A limit was given without a unit. "50,000 of what?" cannot be checked against anything.
    /// </exception>
    public void SetCreditLimit(decimal? limit, SettlementUnit? unit)
    {
        if (limit is null)
        {
            CreditLimit = null;
            CreditLimitUnit = null;
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(limit.Value);
        ArgumentNullException.ThrowIfNull(unit);

        CreditLimit = limit;
        CreditLimitUnit = unit;
    }

    /// <summary>
    /// True when <paramref name="balance"/> in <paramref name="unit"/> would put the customer past
    /// their limit.
    /// </summary>
    /// <remarks>
    /// <para>Takes the balance to test rather than reading one, so a caller may ask about the
    /// balance an entry <i>would</i> produce as easily as the one that exists. Either way the answer
    /// is a flag, not a block — see <see cref="CreditLimit"/>.</para>
    ///
    /// <para>The limit is a ceiling the customer may reach, not one they must stay under, and a
    /// credit balance (the tenant owing them) can never exceed it — there is no risk in that
    /// direction.</para>
    /// </remarks>
    public bool ExceedsCreditLimit(SettlementUnit unit, decimal balance) =>
        Exceeds(CreditLimit, CreditLimitUnit, unit, balance);

    /// <summary>
    /// The same rule for a caller holding the limit as two projected columns rather than the entity —
    /// the balances list reads fifty accounts at a time and has no reason to materialise them.
    /// </summary>
    public static bool Exceeds(
        decimal? creditLimit,
        SettlementUnit? creditLimitUnit,
        SettlementUnit unit,
        decimal balance
    ) => creditLimit is { } limit && creditLimitUnit == unit && balance > limit;

    public void Close() => IsActive = false;

    public void Reopen() => IsActive = true;
}
