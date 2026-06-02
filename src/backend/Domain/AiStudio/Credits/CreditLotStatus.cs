namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// Lifecycle state of a purchased credit lot.
/// </summary>
public enum CreditLotStatus
{
    /// <summary>Has remaining credits and is not yet expired — usable for consumption.</summary>
    Active = 0,

    /// <summary>All credits consumed; no remaining balance.</summary>
    Depleted = 1,

    /// <summary>Validity window passed; any remaining credits were forfeited (recorded as an Expiry transaction).</summary>
    Expired = 2,
}
