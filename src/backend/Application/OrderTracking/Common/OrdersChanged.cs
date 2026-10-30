using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// Orders already on the tenant's panel changed in one save — by ikas through the sync, or by someone in the panel —
/// for the open pages to read their list again, quietly: no ring, that is for an arrival. Says whether the save may have
/// changed which orders may duplicate another, the only saves the "Mükerrerler" count is read again for. One that names no
/// order says the tenant's duplicate window moved: every order's possible duplicates may have changed.
/// </summary>
/// <param name="OrderIds">The orders the save changed; none when only the duplicate window moved.</param>
/// <param name="DuplicatesMayChange">
/// The save may have moved a pair of the duplicate rule (<see cref="OrderDuplicates"/>): an order joined or left it
/// (<see cref="TrackedOrder.InDuplicateRule"/>) or was deleted, one in it changed its customer or day, a piece was
/// added, taken off or renamed, or the window moved.
/// </param>
public sealed record OrdersChanged(IReadOnlyList<int> OrderIds, bool DuplicatesMayChange);
