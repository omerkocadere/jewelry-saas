namespace KuyumSmart.Domain.Vaults;

/// <summary>Where a drawer count has got to.</summary>
public enum VaultCountStatus
{
    /// <summary>Being counted. At most one per drawer — a second would count against a moving target.</summary>
    Open = 1,

    /// <summary>Counted and settled. Any difference has been written into the drawer's history.</summary>
    Closed = 2,

    /// <summary>Abandoned. Nothing was written; the drawer is exactly as it was.</summary>
    Cancelled = 3,
}
