using Hangfire;
using Hangfire.Storage;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;
using KuyumSmart.Domain.Invoicing;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// The automatic invoicing run on Hangfire: a dispatcher every five minutes, and one job for each shop with work.
/// </summary>
/// <remarks>
/// <para><b>The dispatcher only dispatches.</b> It reads which shops have work (<see cref="InvoiceAutoIssueRun.ShopsAsync"/>:
/// automatic invoicing on, an invoice unsettled, or an order invoice ikas may yet cancel or refund), and enqueues one
/// <see cref="RunShopAsync"/> for each — no ikas, no PayFlex, so it is over in a moment
/// however many shops there are. A shop whose last turn is still waiting for a worker gets no second one: when the
/// workers cannot get through every shop in five minutes, the queue would otherwise grow by every shop each dispatch,
/// and each shop run turn after turn as its stale jobs came up.</para>
/// <para><b>Its own queue</b> (<see cref="Queue"/>), served only by the invoicing server
/// (<c>HangfireServiceExtensions</c>): its workers, <see cref="InvoicingOptions.AutoIssueWorkers"/>, are how many shops
/// are invoiced at once, an AI render waiting for a worker never holds up an invoice nor an invoice a render, and a
/// server on older code — which serves only the default queue — never takes a job it cannot load.</para>
/// <para><b>One turn per shop at a time.</b> A shop's job takes the shop's lock — SQL Server's <c>sp_getapplock</c>,
/// through Hangfire's storage — and leaves at once if another job holds it: a long turn still going when the next
/// dispatch comes simply carries on. The lock belongs to its connection, so a server that dies mid-turn never leaves a
/// shop locked.</para>
/// <para><b>Whose rows.</b> The dispatcher reads which shops have work across the platform, in its scope; a shop's turn
/// runs in that shop's own (<see cref="IDataScopeRunner.InShopAsync(int, Func{IServiceProvider, Task})"/>), so the
/// tenant filter is all that narrows what it reads and writes.</para>
/// <para><b>Never retried by Hangfire</b>: the schedule is the retry, and a turn takes up where the last one stopped
/// (<see cref="InvoiceAutoIssueRun"/>). Registered by its own type, not an interface: Hangfire reads these attributes
/// off the type it was handed.</para>
/// </remarks>
[AutomaticRetry(Attempts = 0)]
public sealed class InvoiceAutoIssueJob(
    IDataScopeRunner scopes,
    JobStorage storage,
    IBackgroundJobClient jobs,
    IOptions<InvoicingOptions> options,
    ILogger<InvoiceAutoIssueJob> logger
)
{
    /// <summary>The queue the invoicing jobs go to, and the only one the invoicing server serves.</summary>
    public const string Queue = "invoicing";

    public const string RecurringJobId = "marketplace-invoice-auto";

    /// <summary>
    /// Every turn of the run — five minutes: an order paid now is invoiced within five, plus the shop's own queue of
    /// them. Written from <see cref="InvoicingSettings.AutoIssueEvery"/>, which is also what the settings screen's "the
    /// run is not running" is judged by, so the schedule cannot be changed here and leave that verdict on the old one.
    /// </summary>
    public static readonly string Schedule = $"*/{InvoicingSettings.AutoIssueEvery.Minutes} * * * *";

    /// <summary>Hands each shop with work its own job. The server's <see cref="InvoicingOptions.AutoIssueEnabled"/> stops every shop.</summary>
    public async Task DispatchAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.AutoIssueEnabled)
            return;

        var waiting = WaitingShops();
        var shops = await scopes.InPlatformAsync(services =>
            services.GetRequiredService<InvoiceAutoIssueRun>().ShopsAsync(cancellationToken)
        );
        foreach (var tenantId in shops.Where(shop => !waiting.Contains(shop)))
            jobs.Enqueue<InvoiceAutoIssueJob>(Queue, job => job.RunShopAsync(tenantId, CancellationToken.None));
    }

    /// <summary>The shops with a turn in the queue that no worker has taken yet.</summary>
    private HashSet<int> WaitingShops() =>
        WaitingShopTurns.In<InvoiceAutoIssueJob>(storage, Queue, nameof(RunShopAsync));

    /// <summary>One shop's turn, under the shop's lock — or nothing, if another turn holds it.</summary>
    public async Task RunShopAsync(int tenantId, CancellationToken cancellationToken)
    {
        using var connection = storage.GetConnection();

        IDisposable shopLock;
        try
        {
            shopLock = connection.AcquireDistributedLock($"invoicing-shop:{tenantId}", TimeSpan.Zero);
        }
        catch (DistributedLockTimeoutException)
        {
            // Not a fault but the answer: Hangfire says "held" only by throwing, and a stack trace for every turn that
            // finds its shop busy would bury the log.
#pragma warning disable S6667
            logger.LogInformation("Automatic invoicing: shop {TenantId} is still in its last turn", tenantId);
#pragma warning restore S6667
            return;
        }

        using (shopLock)
            await scopes.InShopAsync(
                tenantId,
                services => services.GetRequiredService<InvoiceAutoIssueRun>().RunAsync(tenantId, cancellationToken)
            );
    }
}
