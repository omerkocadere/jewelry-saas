namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>What the order list's "Arama" filter shows: the orders the tenant is to call, or has called.</summary>
public enum CallFilter
{
    /// <summary>"Aranacaklar": every order holding a call-back day, whichever day it is — the one for next week is listed
    /// now, not first on the day.</summary>
    Planned = 1,

    /// <summary>"Günü gelmiş": only the orders whose call-back day has come — today or past, on the tenant's day: the
    /// calls to make now.</summary>
    Due = 2,

    /// <summary>"Aranmışlar": every order with at least one call on record. A call taken out leaves no mark: an order whose
    /// only call was deleted is not here.</summary>
    Called = 3,
}

public static class CallFilterExtensions
{
    /// <summary>
    /// Whether the list, with no column chosen, runs the soonest call-back day first: the two forms that list orders by
    /// their day. "Aranmışlar" has no day to run by, so it keeps the list's newest-first order.
    /// </summary>
    public static bool RunsByDay(this CallFilter? call) => call is CallFilter.Planned or CallFilter.Due;
}
