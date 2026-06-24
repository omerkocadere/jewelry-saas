namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// Origin of a credit lot — how the credits entered the tenant's wallet.
/// </summary>
public enum CreditSource
{
    /// <summary>Purchased via a prepaid credit package.</summary>
    Purchase = 0,

    /// <summary>Granted as a promotion (free credits).</summary>
    Promo = 1,

    /// <summary>Created by a manual SuperAdmin adjustment.</summary>
    ManualAdjustment = 2,

    /// <summary>Created to return credits from a failed AI Studio job whose original lot was no longer usable.</summary>
    Refund = 3,
}
