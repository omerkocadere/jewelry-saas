namespace KuyumSmart.Application.Common.Interfaces.Messaging;

/// <summary>
/// A command or query that can be priced on a rate lock: the copy of the rates a basket was first
/// priced on, instead of whatever the feed says now.
/// </summary>
/// <remarks>
/// <para><b>On the request, never the handler</b> — the rule <see cref="ITenantScoped"/> follows.
/// <c>RateLockBehaviour</c> inspects the request type at runtime; a handler marked instead compiles,
/// runs, and silently prices live.</para>
///
/// <para><b>The handler does nothing about it.</b> Every rate is read through
/// <c>IExchangeRateService</c>, and the behaviour has pinned that service to the lock's copy before the
/// handler is called.</para>
///
/// <para><b>Never together with <see cref="ICacheableQuery"/>.</b> The cache keys an answer by the
/// query, not by the copy it was priced on, and would hand one basket another basket's prices.</para>
/// </remarks>
public interface IRateLocked
{
    /// <summary>
    /// The lock to price under, or <c>null</c> to price live. An id only: the figures are the server's
    /// own copy and never come from the client.
    /// </summary>
    Guid? RateLockId { get; }
}
