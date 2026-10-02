using Hangfire;
using Hangfire.Storage;
using KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// The automatic invoicing run on Hangfire: a dispatcher every five minutes, and one job for each shop with work.
/// </summary>
/// <remarks>
/// <para><b>The dispatcher only dispatches.</b> It reads which shops have automatic invoicing on or an invoice
/// unsettled, and enqueues one <see cref="RunShopAsync"/> for each — no ikas, no PayFlex, so it is over in a moment
/// however many shops there are.</para>
/// <para><b>Its own queue</b> (<see cref="Queue"/>), served only by the invoicing server
/// (<c>HangfireServiceExtensions</c>): its workers, <see cref="InvoicingOptions.AutoIssueWorkers"/>, are how many shops
/// are invoiced at once, an AI render waiting for a worker never holds up an invoice nor an invoice a render, and a
/// server on older code — which serves only the default queue — never takes a job it cannot load.</para>
/// <para><b>One turn per shop at a time.</b> A shop's job takes the shop's lock — SQL Server's <c>sp_getapplock</c>,
/// through Hangfire's storage — and leaves at once if another job holds it: a long turn still going when the next
/// dispatch comes simply carries on. The lock belongs to its connection, so a server that dies mid-turn never leaves a
/// shop locked.</para>
/// <para><b>Never retried by Hangfire</b>: the schedule is the retry, and a turn takes up where the last one stopped
/// (<see cref="InvoiceAutoIssueRun"/>). Registered by its own type, not an interface: Hangfire reads these attributes
/// off the type it was handed.</para>
/// </remarks>
[AutomaticRetry(Attempts = 0)]
public sealed class InvoiceAutoIssueJob(
    InvoiceAutoIssueRun run,
    JobStorage storage,
    IBackgroundJobClient jobs,
    IOptions<InvoicingOptions> options,
    ILogger<InvoiceAutoIssueJob> logger
)
{
    /// <summary>The queue the invoicing jobs go to, and the only one the invoicing server serves.</summary>
    public const string Queue = "invoicing";

    public const string RecurringJobId = "marketplace-invoice-auto";

    /// <summary>Every five minutes: an order paid now is invoiced within five, plus the shop's own queue of them.</summary>
    public const string Schedule = "*/5 * * * *";

    /// <summary>Hands each shop with work its own job. The server's <see cref="InvoicingOptions.AutoIssueEnabled"/> stops every shop.</summary>
    public async Task DispatchAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.AutoIssueEnabled)
            return;

        foreach (var tenantId in await run.ShopsAsync(cancellationToken))
            jobs.Enqueue<InvoiceAutoIssueJob>(Queue, job => job.RunShopAsync(tenantId, CancellationToken.None));
    }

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
            logger.LogInformation("Automatic invoicing: shop {TenantId} is still in its last turn", tenantId);
            return;
        }

        using (shopLock)
            await run.RunAsync(tenantId, cancellationToken);
    }
}
