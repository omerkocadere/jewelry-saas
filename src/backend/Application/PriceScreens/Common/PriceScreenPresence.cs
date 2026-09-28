namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>
/// How the server knows a TV is still there: an open stream records it now and then, and the admin list
/// reads that record. Both sides live here so the badge can never ask for a fresher record than the
/// stream writes.
/// </summary>
public static class PriceScreenPresence
{
    /// <summary>How often an open stream stamps its screen's <c>LastSeenAt</c> — besides once on connect.</summary>
    public static readonly TimeSpan TouchEvery = TimeSpan.FromMinutes(5);

    /// <summary>
    /// A screen stamped within this long is still connected: one stamp interval, plus a minute for the
    /// three-second tick that carries the stamp and the write behind it.
    /// </summary>
    public static readonly TimeSpan OnlineWithin = TouchEvery + TimeSpan.FromMinutes(1);
}
