namespace KuyumSmart.Domain.Sales;

/// <summary>Who absorbs the bank's card commission.</summary>
/// <remarks>
/// A real negotiation at the counter, not a setting: the tenant eats it to close the sale, or the
/// customer pays it to get the instalments. Which one it was changes what the tenant actually received,
/// so it is recorded per tender line rather than assumed per tenant.
/// </remarks>
public enum CommissionBearer
{
    /// <summary>The tenant pays. The customer is charged the face amount; the bank remits less.</summary>
    Store = 1,

    /// <summary>The customer pays. The card is charged more than the goods came to.</summary>
    Customer = 2,
}
