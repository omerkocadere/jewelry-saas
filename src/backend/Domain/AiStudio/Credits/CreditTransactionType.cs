namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// Type of a ledger entry in the credit wallet. The sign of <see cref="CreditTransaction.Amount"/>
/// follows the type: grants are positive, consumption and expiry are negative.
/// </summary>
public enum CreditTransactionType
{
    /// <summary>Credits added by purchasing a package (+).</summary>
    Purchase = 0,

    /// <summary>Credits deducted to produce AI Studio variations (−).</summary>
    Consumption = 1,

    /// <summary>Credits returned after a failed job (+).</summary>
    Refund = 2,

    /// <summary>Remaining credits forfeited when a lot expired (−).</summary>
    Expiry = 3,

    /// <summary>Credits granted as a promotion (+).</summary>
    PromoGrant = 4,

    // 5 was ManualAdjustment — a SuperAdmin correction nothing could ever produce, because no caller
    // passed the CreditSource it was derived from. It reached the tenant only as a filter option in the
    // ledger that could never match a row. The number stays retired so a future value cannot collide with
    // it, and if the correction feature is built the type comes back with the command that writes it.
}
