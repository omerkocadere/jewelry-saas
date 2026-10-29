using Hangfire;
using Hangfire.Storage;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.OrderTracking.Sync;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// The order-tracking panel's web-shop sync on Hangfire: a dispatcher every two minutes, and one job per shop.
/// </summary>
/// <remarks>
/// <para><b>Two minutes</b>: a web order shows on the panel — and rings — within about two minutes of being placed, as
/// the shop asked ("dakika dakika"). Each turn reads only what changed since the last, a call or two to ikas, well
/// inside its budget of fifty calls in ten seconds per app.</para>
/// <para><b>Its own queue</b> (<see cref="Queue"/>), served only by its own server (<c>HangfireServiceExtensions</c>): an
/// AI render waiting for a worker never holds up a web order, and a server on older code — which serves only the
/// default queue — never takes a job it cannot load. A shop whose last turn is still waiting for a worker gets no
/// second one (<see cref="WaitingShopTurns"/>).</para>
/// <para><b>One turn per shop at a time</b>, under the shop's lock (<c>sp_getapplock</c> through Hangfire's storage): a
/// turn still reading when the next is due — or the owner's "sync now" — leaves at once instead of bringing an order
/// in twice. What the owner asked for is in the shop's settings, so the next turn does it. The database's unique index
/// on ikas's order id is the second guard.</para>
/// <para><b>Whose rows.</b> The dispatcher lists the shops across the platform, in its scope; a shop's turn runs in
/// that shop's own (<see cref="IDataScopeRunner.InShopAsync(int, Func{IServiceProvider, Task})"/>), so the tenant
/// filter is all that narrows what it reads and writes.</para>
/// <para><b>Never retried by Hangfire</b>: the schedule is the retry, and a turn takes up where the last one stopped.
/// Registered by its own type: Hangfire reads these attributes off the type it was handed.</para>
/// </remarks>
[AutomaticRetry(Attempts = 0)]
public sealed class OrderTrackingSyncJob(
    IDataScopeRunner scopes,
    JobStorage storage,
    IBackgroundJobClient jobs,
    ILogger<OrderTrackingSyncJob> logger
) : IOrderTrackingSyncScheduler
{
    /// <summary>The queue the sync's jobs go to, and the only one its server serves.</summary>
    public const string Queue = "order-tracking";

    /// <summary>
    /// How many shops are read at once. A turn is a call or two to ikas and over in seconds, so two keep up with many
    /// shops in two minutes — and one is left while the other waits on a slow ikas.
    /// </summary>
    public const int Workers = 2;

    public const string RecurringJobId = "order-tracking-sync";

    public const string Schedule = "*/2 * * * *";

    /// <summary>Hands each shop with an ikas store and the panel its own turn, unless one is already waiting.</summary>
    public async Task DispatchAsync(CancellationToken cancellationToken)
    {
        var waiting = Waiting();
        var shops = await scopes.InPlatformAsync(services =>
            services.GetRequiredService<OrderTrackingSync>().ShopsAsync(cancellationToken)
        );
        foreach (var tenantId in shops.Where(shop => !waiting.Contains(shop)))
            Enqueue(tenantId);
    }

    /// <summary>One shop's turn, under the shop's lock — or nothing, if another turn holds it.</summary>
    public async Task RunShopAsync(int tenantId, CancellationToken cancellationToken)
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
            await scopes.InShopAsync(
                tenantId,
                services => services.GetRequiredService<OrderTrackingSync>().RunAsync(tenantId, cancellationToken)
            );
    }

    /// <summary>
    /// A turn now, queued like a scheduled one — the owner's "sync now", or a changed setting. A turn already waiting
    /// for a worker will read the settings it was asked through, so none is added beside it.
    /// </summary>
    public void RunNow(int tenantId)
    {
        if (!Waiting().Contains(tenantId))
            Enqueue(tenantId);
    }

    private HashSet<int> Waiting() => WaitingShopTurns.In<OrderTrackingSyncJob>(storage, Queue, nameof(RunShopAsync));

    private void Enqueue(int tenantId) =>
        jobs.Enqueue<OrderTrackingSyncJob>(Queue, job => job.RunShopAsync(tenantId, CancellationToken.None));
}
