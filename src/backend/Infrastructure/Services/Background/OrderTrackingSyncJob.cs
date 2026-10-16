using Hangfire;
using Hangfire.Storage;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Sync;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// The order-tracking panel's web-shop sync on Hangfire: a dispatcher every two minutes, and one job per shop.
/// </summary>
/// <remarks>
/// <para><b>Two minutes</b>: a web order shows on the panel — and rings — within about two minutes of being placed, as
/// the shop asked ("dakika dakika"). Each turn reads only what changed since the last, a call or two to ikas, well
/// inside its budget of fifty calls in ten seconds per app.</para>
/// <para><b>One turn per shop at a time</b>, under the shop's lock (<c>sp_getapplock</c> through Hangfire's storage): a
/// turn still reading when the next is due — or the owner's "sync now" — leaves at once instead of bringing an order
/// in twice. The database's unique index on ikas's order id is the second guard.</para>
/// <para><b>Never retried by Hangfire</b>: the schedule is the retry, and a turn takes up where the last one stopped.
/// Registered by its own type: Hangfire reads these attributes off the type it was handed.</para>
/// </remarks>
[AutomaticRetry(Attempts = 0)]
public sealed class OrderTrackingSyncJob(
    OrderTrackingSync sync,
    JobStorage storage,
    IBackgroundJobClient jobs,
    ILogger<OrderTrackingSyncJob> logger
) : IOrderTrackingSyncScheduler
{
    public const string RecurringJobId = "order-tracking-sync";

    public const string Schedule = "*/2 * * * *";

    /// <summary>Hands each shop with an ikas store and the panel its own turn.</summary>
    public async Task DispatchAsync(CancellationToken cancellationToken)
    {
        foreach (var tenantId in await sync.ShopsAsync(cancellationToken))
            jobs.Enqueue<OrderTrackingSyncJob>(job => job.RunShopAsync(tenantId, false, CancellationToken.None));
    }

    /// <summary>One shop's turn, under the shop's lock — or nothing, if another turn holds it.</summary>
    public async Task RunShopAsync(int tenantId, bool refreshCatalog, CancellationToken cancellationToken)
    {
        using var connection = storage.GetConnection();

        IDisposable shopLock;
        try
        {
            shopLock = connection.AcquireDistributedLock($"order-tracking-shop:{tenantId}", TimeSpan.Zero);
        }
        catch (DistributedLockTimeoutException)
        {
            // Not a fault but the answer: Hangfire says "held" only by throwing.
#pragma warning disable S6667
            logger.LogInformation("Order tracking sync: shop {TenantId} is still in its last turn", tenantId);
#pragma warning restore S6667
            return;
        }

        using (shopLock)
            await sync.RunAsync(tenantId, refreshCatalog, cancellationToken);
    }

    /// <summary>A turn now, queued like a scheduled one — the owner's "sync now", or a changed mapping.</summary>
    public void RunNow(int tenantId, bool refreshCatalog) =>
        jobs.Enqueue<OrderTrackingSyncJob>(job => job.RunShopAsync(tenantId, refreshCatalog, CancellationToken.None));
}
