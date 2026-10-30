namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// Orders already on the tenant's panel changed in one save — by ikas through the sync, or by someone in the panel —
/// for the open pages to read their list again, quietly: no ring, that is for an arrival. Says whether the save may have
/// changed which orders may duplicate another, the only saves the "Mükerrerler" count is read again for.
/// </summary>
/// <param name="OrderIds">The orders the save changed.</param>
/// <param name="DuplicatesMayChange">
/// The save touched what the duplicate rule reads (<see cref="OrderDuplicates"/>): an order's kind, status, dismissal,
/// customer or day, an order deleted, or a piece added, taken off or renamed.
/// </param>
public sealed record OrdersChanged(IReadOnlyList<int> OrderIds, bool DuplicatesMayChange);
