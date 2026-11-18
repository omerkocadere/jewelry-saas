namespace KuyumSmart.Domain.Counterparties;

/// <summary>
/// What a card is to the tenant: someone it sells to, or someone it buys its goods from.
/// </summary>
/// <remarks>
/// <para><b>One card, one account, whichever side it is on.</b> A workshop is a card like any other —
/// a name, a phone, a tax number and a current account that runs in lira, dollars and has at once —
/// and the ledger already says who owes whom by the sign of a balance. So a supplier is not a second
/// entity with a second ledger: a firm the tenant both buys from and sells to keeps one balance, which
/// is the only way the two net off.</para>
///
/// <para><b>Not <see cref="CounterpartyType"/>.</b> That one is the legal form — a person or a company —
/// and decides which identity an invoice needs. A workshop can be either.</para>
///
/// <para><b>The role is also a boundary.</b> What a supplier is owed says what the tenant paid for its
/// goods, so a card that is not a <see cref="Customer"/> is read only by those who may see cost
/// (<c>ICurrentUser.CanSeeProductCost</c>). <see cref="Customer"/> is 0 so every card that predates the
/// role is one.</para>
/// </remarks>
public enum CounterpartyRole
{
    /// <summary>Someone the tenant sells to over the counter.</summary>
    Customer = 0,

    /// <summary>A wholesaler (toptancı) the tenant buys finished goods from.</summary>
    Wholesaler = 1,

    /// <summary>A workshop (atölye) that makes the goods and is paid labour for them.</summary>
    Workshop = 2,
}

public static class CounterpartyRoleExtensions
{
    /// <summary>Whether goods are bought from a card of this role — the two that are not a customer.</summary>
    public static bool IsSupplier(this CounterpartyRole role) =>
        role is CounterpartyRole.Wholesaler or CounterpartyRole.Workshop;
}
