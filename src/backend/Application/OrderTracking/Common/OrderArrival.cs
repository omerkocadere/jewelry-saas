namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>A new order on the tenant's panel — for the open pages to ring and refresh.</summary>
/// <param name="EnteredBy">Who typed it; null for a web order. Their own pages refresh but do not ring.</param>
public sealed record OrderArrival(int OrderId, int? EnteredBy);
