using Hangfire;
using Hangfire.SqlServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.Background;

internal static class HangfireServiceExtensions
{
    // Hangfire (SQL-backed) — durable background orchestration for the AI Studio render pipeline, the recurring
    // credit-lot expiry sweep, the automatic invoicing of online orders and the order panel's web-shop sync. Shares the
    // application database; Hangfire auto-creates its own [HangFire] schema on first run, so no EF migration is involved.
    internal static IServiceCollection AddHangfireInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment env
    )
    {
        var connection = HangfireSqlConnection.Tag(
            configuration.GetConnectionString(env.IsProduction() ? "ProdConnection" : "TestConnection")
        );
        services.AddHangfire(config =>
            config
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                .UseSqlServerStorage(
                    connection,
                    new SqlServerStorageOptions
                    {
                        CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
                        SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
                        QueuePollInterval = TimeSpan.Zero,
                        UseRecommendedIsolationLevel = true,
                        DisableGlobalLocks = true,
                    }
                )
        );
        // A process that takes no background work still enqueues: the server's workers run what it adds.
        if (!BackgroundWork.IsEnabled(configuration))
            return services;

        // The default queue: AI Studio's renders and the credit sweep.
        services.AddHangfireServer();

        // Automatic invoicing, on a server and queue of its own: its worker count is how many tenants are invoiced at once
        // (see InvoiceAutoIssueJob), and an AI render waiting for a worker never holds up an invoice, nor one a render.
        services.AddHangfireServer(
            (provider, server) =>
            {
                server.ServerName = $"{Environment.MachineName}:{InvoiceAutoIssueJob.Queue}";
                server.Queues = [InvoiceAutoIssueJob.Queue];
                server.WorkerCount = provider.GetRequiredService<IOptions<InvoicingOptions>>().Value.AutoIssueWorkers;
            }
        );

        // The order panel's web-shop sync, likewise on its own (see OrderTrackingSyncJob): a web order rings within two
        // minutes however long the renders queue.
        services.AddHangfireServer(
            (_, server) =>
            {
                server.ServerName = $"{Environment.MachineName}:{OrderTrackingSyncJob.Queue}";
                server.Queues = [OrderTrackingSyncJob.Queue];
                server.WorkerCount = OrderTrackingSyncJob.Workers;
            }
        );

        services.AddHostedService<RecurringJobsKeeper>();

        return services;
    }
}
