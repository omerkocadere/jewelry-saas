using Hangfire;
using Hangfire.Storage;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;
using KuyumSmart.Domain.Invoicing;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// The automatic invoicing run on Hangfire: a dispatcher every five minutes, and one job for each tenant with work.
/// </summary>
/// <remarks>
/// <para><b>The dispatcher only dispatches.</b> It reads which tenants have work (<see cref="InvoiceAutoIssueRun.TenantsAsync"/>:
/// automatic invoicing on, an invoice unsettled, or an order invoice ikas may yet cancel or refund), and enqueues one
/// <see cref="RunTenantAsync"/> for each — no ikas, no PayFlex, so it is over in a moment
/// however many tenants there are. A tenant whose last turn is still waiting for a worker gets no second one: when the
/// workers cannot get through every tenant in five minutes, the queue would otherwise grow by every tenant each
/// dispatch, and each tenant run turn after turn as its stale jobs came up.</para>
/// <para><b>Its own queue</b> (<see cref="Queue"/>), served only by the invoicing server
/// (<c>HangfireServiceExtensions</c>): its workers, <see cref="InvoicingOptions.AutoIssueWorkers"/>, are how many
/// tenants are invoiced at once, an AI render waiting for a worker never holds up an invoice nor an invoice a render,
/// and a server on older code — which serves only the default queue — never takes a job it cannot load.</para>
/// <para><b>One turn per tenant at a time.</b> A tenant's job takes the tenant's lock — SQL Server's
/// <c>sp_getapplock</c>, through Hangfire's storage — and leaves at once if another job holds it: a long turn still
/// going when the next dispatch comes simply carries on. The lock belongs to its connection, so a server that dies
/// mid-turn never leaves a tenant locked.</para>
/// <para><b>Whose rows.</b> The dispatcher reads which tenants have work across the platform, in its scope; a tenant's
/// turn runs in that tenant's own (<see cref="IDataScopeRunner.InTenantAsync(int, Func{IServiceProvider, Task})"/>), so
/// the tenant filter is all that narrows what it reads and writes.</para>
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
    /// Every turn of the run — five minutes: an order paid now is invoiced within five, plus the tenant's own queue of
    /// them. Written from <see cref="InvoicingSettings.AutoIssueEvery"/>, which is also what the settings screen's "the
    /// run is not running" is judged by, so the schedule cannot be changed here and leave that verdict on the old one.
    /// </summary>
    public static readonly string Schedule = $"*/{InvoicingSettings.AutoIssueEvery.Minutes} * * * *";

    /// <summary>Hands each tenant with work its own job. The server's <see cref="InvoicingOptions.AutoIssueEnabled"/> stops every tenant.</summary>
    public async Task DispatchAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.AutoIssueEnabled)
            return;

        var waiting = WaitingTenants();
        var tenants = await scopes.InPlatformAsync(services =>
            services.GetRequiredService<InvoiceAutoIssueRun>().TenantsAsync(cancellationToken)
        );
        foreach (var tenantId in tenants.Where(tenant => !waiting.Contains(tenant)))
            jobs.Enqueue<InvoiceAutoIssueJob>(Queue, job => job.RunTenantAsync(tenantId, CancellationToken.None));
    }

    /// <summary>The tenants with a turn in the queue that no worker has taken yet.</summary>
    private HashSet<int> WaitingTenants() =>
        WaitingTenantTurns.In<InvoiceAutoIssueJob>(storage, Queue, nameof(RunTenantAsync));

    /// <summary>One tenant's turn, under the tenant's lock — or nothing, if another turn holds it.</summary>
    public async Task RunTenantAsync(int tenantId, CancellationToken cancellationToken)
    {
        using var connection = storage.GetConnection();

        IDisposable tenantLock;
        try
        {
            tenantLock = connection.AcquireDistributedLock($"invoicing-tenant:{tenantId}", TimeSpan.Zero);
        }
        catch (DistributedLockTimeoutException)
        {
            // Not a fault but the answer: Hangfire says "held" only by throwing, and a stack trace for every turn that
            // finds its tenant busy would bury the log.
#pragma warning disable S6667
            logger.LogInformation("Automatic invoicing: tenant {TenantId} is still in its last turn", tenantId);
#pragma warning restore S6667
            return;
        }

        using (tenantLock)
            await scopes.InTenantAsync(
                tenantId,
                services => services.GetRequiredService<InvoiceAutoIssueRun>().RunAsync(tenantId, cancellationToken)
            );
    }
}
