namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// Orders already on the tenant's panel changed in one save — by ikas through the sync, or by someone in the panel —
/// for the open pages to read their list again, quietly: no ring, that is for an arrival.
/// </summary>
public sealed record OrdersChanged(IReadOnlyList<int> OrderIds);
