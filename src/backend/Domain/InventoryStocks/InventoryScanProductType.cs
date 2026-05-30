namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// Classifies products in an inventory scan report relative to the snapshot.
/// </summary>
public enum InventoryScanProductType
{
    /// <summary>Scanned ∩ Snapshot — product was in store AND got scanned.</summary>
    Found,

    /// <summary>Snapshot − Scanned — product was in store but NOT scanned (potential loss).</summary>
    Missing,

    /// <summary>Scanned − Snapshot — scanned but not in active snapshot (sold/deleted/another store).</summary>
    Surplus,

    /// <summary>Stock rows whose state transitioned during the scan window (e.g. Active → Sold/Archived). Excluded from Found/Missing to avoid race-condition misclassification.</summary>
    StateChanged,
}
