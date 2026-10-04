namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Errors about a rate lock — the copy of the rates a basket is priced and sealed on.
/// </summary>
public static class RateLockErrors
{
    /// <summary>
    /// The request named a lock that no longer answers: its time is up, or the server never held it —
    /// which, after a restart, is every lock there was.
    /// </summary>
    /// <remarks>
    /// <para>A conflict, not a validation failure: the request is well formed, and would have worked a
    /// minute ago. The counter answers it the same way either time — it opens a new lock and prices the
    /// basket again — which is why "expired" and "unknown" are one code.</para>
    ///
    /// <para>Never answered by pricing live instead. A basket half priced on one copy and half on
    /// another is the fault the lock exists to remove.</para>
    /// </remarks>
    public static readonly Error Expired = Error.Conflict(
        "RateLock.Expired",
        "The rate lock is unknown or has expired. Open a new one and price the basket again."
    );
}
