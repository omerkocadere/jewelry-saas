namespace KuyumSmart.Application.Counterparties.Common;

/// <summary>
/// The "who owes me" filter on the customer list.
/// </summary>
/// <remarks>
/// Judged across every settlement unit, not one of them: a customer who owes 12 grams of has and
/// nothing in lira is a debtor, and a filter that only looked at the lira row would hide exactly the
/// customers this screen exists to surface.
/// </remarks>
public enum CounterpartyBalanceFilter
{
    /// <summary>Owes the tenant in at least one unit.</summary>
    Debtor = 0,

    /// <summary>Is owed by the tenant, and owes nothing in any unit.</summary>
    Creditor = 1,

    /// <summary>Square in every unit.</summary>
    Settled = 2,
}
