using System.Threading.RateLimiting;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// Each tenant's call budget at ikas, kept on this side: at most <see cref="IkasOptions.CallBudget"/> calls in any
/// <see cref="IkasOptions.CallWindow"/>, per app — and every tenant brings its own app, so per client id.
/// </summary>
/// <remarks>
/// <para><b>Why here and not at our own endpoints.</b> One request of ours is one ikas call or a dozen — a search of
/// several words reads up to ten pages, and its counts as many again — and a tenant's staff search from several phones
/// at once. Only the calls themselves can be counted against ikas's 50 in ten seconds, and ikas answers every call past
/// it with a 429 that counts toward the error rate at which it blocks the app for an hour. Kept under it here, a burst
/// never reaches ikas to be refused.</para>
/// <para><b>A call past the budget waits its turn</b>, oldest first, rather than failing: a jeweler's second search right
/// after a broad first is a second or two slower, not an error. Only a call that would wait longer than a whole window
/// — more than the budget's refill already queued — is refused, as <see cref="MarketplaceErrors.RateLimited"/>, without
/// ever being sent.</para>
/// <para>A token bucket of <see cref="IkasOptions.CallBurst"/> refilled by the rest of the budget across the window, so
/// no window holds more than the budget, however its edges fall. One per process: the server is one IIS site.</para>
/// </remarks>
internal sealed class IkasCallBudget : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter;

    public IkasCallBudget(IOptions<IkasOptions> options)
    {
        var budget = options.Value;
        var refill = budget.CallBudget - budget.CallBurst;
        _limiter = PartitionedRateLimiter.Create<string, string>(clientId =>
            RateLimitPartition.GetTokenBucketLimiter(
                clientId,
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = budget.CallBurst,
                    TokensPerPeriod = 1,
                    ReplenishmentPeriod = budget.CallWindow / refill,
                    QueueLimit = refill,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true,
                }
            )
        );
    }

    /// <summary>
    /// A turn for one call with this app — at once while the budget lasts, else once it refills. Check
    /// <see cref="RateLimitLease.IsAcquired"/>: false means the wait would outlast a window, and the call must not be sent.
    /// </summary>
    /// <param name="clientId">The app's client id: the budget is ikas's per app.</param>
    /// <param name="cancellationToken">The caller's: a request that leaves stops waiting for its turn.</param>
    public ValueTask<RateLimitLease> TakeTurnAsync(string clientId, CancellationToken cancellationToken) =>
        _limiter.AcquireAsync(clientId, permitCount: 1, cancellationToken);

    public void Dispose() => _limiter.Dispose();
}
