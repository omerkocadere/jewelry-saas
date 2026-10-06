namespace KuyumSmart.Domain.StockPurchases;

/// <summary>Where a stock purchase stands. There is no draft: one is recorded whole, or not at all.</summary>
public enum StockPurchaseStatus
{
    Completed = 1,

    /// <summary>Reversed — the goods are out of the drawer again and the debt is off the account.</summary>
    Cancelled = 2,
}
