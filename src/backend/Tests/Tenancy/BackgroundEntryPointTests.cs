using System.Collections.Concurrent;
using System.Security.Cryptography;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using KuyumSmart.Application;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Common.Interfaces.Storage;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Infrastructure;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Seeders;
using KuyumSmart.Infrastructure.Services.Background;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.Invoicing;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// Nothing that runs with no request behind it — the startup seeder, a hosted service, a Hangfire job — reads the
/// database before it has named its data scope: reading a scope nobody set throws, and each of them is run once here
/// to show it never does.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class BackgroundEntryPointTests(SqlServerFixture fixture)
{
    /// <summary>What reading an unset scope throws: the words the entry points are checked for.</summary>
    private const string NoScope =
        "No data scope: set it in the request pipeline or run the work through IDataScopeRunner";

    /// <summary>
    /// The framework's own hosted services, by type name, and why the test does not run them. Any other hosted service
    /// the wiring registers, of whatever assembly or registration shape, is the app's and must be run once below.
    /// </summary>
    private static readonly Dictionary<string, string> NotTheApps = new(StringComparer.Ordinal)
    {
        ["Hangfire.BackgroundJobServerHostedService"] =
            "Hangfire's own server: it runs the jobs, which this test runs itself, one at a time and in sight",
        ["Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckPublisherHostedService"] =
            "publishes health checks to registered publishers, of which there are none",
        ["Microsoft.AspNetCore.DataProtection.Internal.DataProtectionHostedService"] =
            "loads the data-protection key ring, which the app keeps on disk, not in its database",
    };

    /// <summary>
    /// The startup seeder, every hosted service the app registers and every Hangfire job it schedules or queues, each
    /// resolved from the app's own wiring and run once: none reads the database before it has named its scope.
    /// </summary>
    /// <remarks>
    /// <para>On a database of its own in the container: the jobs act on every tenant they find, so they find only the
    /// tenants this test made, and the rows they write — rates, a freeze list, Hangfire's schema — go when it does.</para>
    /// <para>Hangfire's client and scheduler are recorders: what the keeper registers and what a job queues are run here,
    /// one at a time, as a worker would run them — each in a DI scope of its own, which the job's own data scope is not.
    /// Nothing outside is called: ikas, PayFlex, MASAK and object storage are doubles, and the rate feed is the app's
    /// sample.</para>
    /// <para>A hosted service catches and logs what its iteration throws, so the log is read as well as the throw.</para>
    /// </remarks>
    [RequiresDockerFact]
    public async Task Every_background_entry_point_establishes_a_scope()
    {
        await using var database = await MarkedMigratedAsync(fixture);
        var log = new RecordingLoggerProvider();
        var jobs = new RecordingJobs();
        await using var services = AppServices(database.ConnectionString, log, jobs);
        var failures = new List<string>();
        try
        {
            await Attempt("DatabaseSeeder", () => DatabaseSeeder.SeedAsync(services), failures);
            await SeedTenantsAsync(services);
            var orderTenant = await OrderTenantAsync(services);

            // Every hosted service the wiring registers, by type or by factory: the framework's own are named above,
            // and one this test does not know fails it.
            foreach (var hosted in services.GetServices<IHostedService>())
            {
                if (!NotTheApps.ContainsKey(hosted.GetType().FullName!))
                    await Attempt(hosted.GetType().Name, () => RunOnceAsync(services, hosted, jobs), failures);
            }

            // The owner's "sync now": the order panel's turn, which the dispatch hands only to a tenant whose plan has it.
            ActivatorUtilities.CreateInstance<OrderTrackingSyncJob>(services).RunNow(orderTenant);
            var run = new HashSet<string>();
            while (jobs.Next() is { } job)
            {
                var name = $"{job.Type.Name}.{job.Method.Name}";
                run.Add(name);
                await Attempt(name, () => PerformAsync(services, job), failures);
            }

            string[] expected =
            [
                "CreditExpirySweeper.SweepAsync",
                "FreezeListRefreshJob.RunAsync",
                "InvoiceAutoIssueJob.DispatchAsync",
                "InvoiceAutoIssueJob.RunTenantAsync",
                "OrderTrackingSyncJob.DispatchAsync",
                "OrderTrackingSyncJob.RunTenantAsync",
                "AiStudioRenderJob.RunAsync",
            ];
            failures.AddRange(expected.Where(name => !run.Contains(name)).Select(name => $"{name}: never ran"));
            failures.AddRange(
                log.Exceptions.Where(e => Carries(e.Exception, NoScope))
                    .Select(e => $"{e.Category}: logged {e.Exception}")
            );
            Assert.True(failures.Count == 0, string.Join("\n\n", failures));
        }
        finally
        {
            // The wiring's AddHangfire pointed Hangfire's process-wide storage at this test's database, which goes
            // with it.
            JobStorage.Current = null;
        }
    }

    /// <summary>
    /// The app's wiring (<c>AddApplication</c>, <c>AddInfrastructure</c>) on <paramref name="connectionString"/>, as
    /// Development with background work on and the Api's own settings files.
    /// </summary>
    /// <remarks>None of the <c>.env</c> secrets: the key that seals a tenant's secrets (32 zero bytes), the render
    /// vendor's key and the picture links' signing key (a fresh RSA key) are made up here.</remarks>
    private static ServiceProvider AppServices(string connectionString, RecordingLoggerProvider log, RecordingJobs jobs)
    {
        var api = Path.Combine(RepositoryRoot.Path, "src", "backend", "Api");
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(api, "appsettings.json"))
            .AddJsonFile(Path.Combine(api, "appsettings.Development.json"))
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:TestConnection"] = connectionString,
                    ["BackgroundWork:Enabled"] = "true",
                    ["ExchangeRate:UseDevFeed"] = "true",
                    ["SecretProtection:Key"] = Convert.ToBase64String(new byte[32]),
                    ["SuperAdmin:Email"] = "platform@example.com",
                    ["SuperAdmin:Password"] = "Platform-test-1",
                    ["AiStudio:KieAi:ApiKey"] = "never-called",
                    ["AWS:CloudFront:PrivateKeyPem"] = RSA.Create(2048).ExportRSAPrivateKeyPem(),
                }
            )
            .Build();
        var environment = new HostingEnvironment
        {
            EnvironmentName = Environments.Development,
            ApplicationName = "KuyumSmart.Api",
            ContentRootPath = AppContext.BaseDirectory,
        };

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(environment);
        services.AddLogging(builder => builder.AddProvider(log));
        services.AddApplication().AddInfrastructure(configuration, environment);

        services.AddSingleton<IBackgroundJobClient>(jobs);
        services.AddSingleton<IRecurringJobManager>(jobs);
        services.AddSingleton<IIkasClient>(new QuietIkas());
        services.AddSingleton<IIkasShopReader>(new QuietTenant());
        services.AddSingleton<IPayFlexClient>(new FakePayFlex());
        services.AddSingleton<IFreezeListSource>(new FakeFreezeListSource { Answer = FakeFreezeListSource.List(3) });
        services.AddScoped<IObjectStorage, QuietStorage>();

        return services.BuildServiceProvider();
    }

    /// <summary>One iteration of the app's hosted service <paramref name="hosted"/>, as the host would run it.</summary>
    private static async Task RunOnceAsync(IServiceProvider services, IHostedService hosted, RecordingJobs jobs)
    {
        switch (hosted)
        {
            case QrScanAutoCancelService qrScans:
                await qrScans.SweepAsync(CancellationToken.None);
                return;
            case AiStudioJobSweeper renders:
                await renders.SweepAsync(CancellationToken.None);
                return;
            case RateFeedWatcher watcher:
                var feed = services.GetRequiredService<RateFeed>();
                await RunUntilAsync(watcher, () => feed.LastReadAt is not null || feed.FailingSince is not null);
                return;
            case DevExchangeRateFeedService devFeed:
                await RunUntilAsync(devFeed, () => RatesWritten(services));
                return;
            case RecurringJobsKeeper keeper:
                await RunUntilAsync(keeper, () => jobs.Registered >= 4);
                return;
            default:
                throw new InvalidOperationException(
                    $"{hosted.GetType().FullName} is a hosted service this test does not know how to run once"
                );
        }
    }

    /// <summary>Starts <paramref name="service"/>, waits until <paramref name="done"/> (or it stops), and stops it.</summary>
    private static async Task RunUntilAsync(BackgroundService service, Func<bool> done)
    {
        await service.StartAsync(CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!done() && service.ExecuteTask is { IsCompleted: false } && DateTime.UtcNow < deadline)
            await Task.Delay(50);
        await service.StopAsync(CancellationToken.None);
        Assert.True(done(), $"{service.GetType().Name} did not finish an iteration");
    }

    /// <summary>Whether the rate feed has written: a read of the rate table, in the platform scope.</summary>
    private static bool RatesWritten(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        scope.ServiceProvider.GetRequiredService<DataScopeHolder>().SetOnce(DataScope.Platform);
        return scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ExchangeRates.Any();
    }

    /// <summary>What a Hangfire worker does with a job: a DI scope of its own, the job's type from it, the method called.</summary>
    private static async Task PerformAsync(IServiceProvider services, Job job)
    {
        await using var scope = services.CreateAsyncScope();
        var instance = ActivatorUtilities.GetServiceOrCreateInstance(scope.ServiceProvider, job.Type);
        await (Task)job.Method.Invoke(instance, [.. job.Args])!;
    }

    private static async Task Attempt(string name, Func<Task> work, List<string> failures)
    {
        try
        {
            await work();
        }
        catch (Exception exception)
        {
            failures.Add($"{name}: threw {exception}");
        }
    }

    private static bool Carries(Exception? exception, string message)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e.Message.Contains(message, StringComparison.Ordinal))
                return true;
            if (e is AggregateException aggregate && aggregate.InnerExceptions.Any(inner => Carries(inner, message)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The tenants the background work finds: one invoicing on its own, one with its ikas store for the order panel, a
    /// QR scan left open, a render never picked up, a lot of credits that lapsed.
    /// </summary>
    private static async Task SeedTenantsAsync(IServiceProvider services)
    {
        var protector = services.GetRequiredService<ISecretProtector>();
        var invoicing = await NewTenantAsync(services);
        await InTenantAsync(
            services,
            invoicing,
            async db =>
            {
                Connect(db, invoicing, protector);
                var settings = InvoicingTestData.Settings();
                Assert.True(settings.SetAutoIssue(true, DateTimeOffset.UtcNow.AddHours(-1)).IsSuccess);
                db.InvoicingSettings.Add(settings);

                var store = new Store { Name = "Vitrin" };
                db.Stores.Add(store);
                await db.SaveChangesAsync();
                db.InventoryStocks.Add(
                    new InventoryStock
                    {
                        StoreId = store.Id,
                        StoreName = store.Name,
                        ScanType = InventoryScanType.QrCode,
                        Status = InventoryStockStatus.Open,
                    }
                );
                db.AiStudioJobs.Add(
                    new AiStudioJob
                    {
                        Status = AiStudioJobStatus.Queued,
                        SourceImageKey = "sources/stranded.webp",
                        CreativeDirectionKey = "auto",
                        VariationCount = 1,
                    }
                );
                db.CreditLots.Add(
                    CreditLot.Create(
                        invoicing,
                        4m,
                        DateTimeOffset.UtcNow.AddDays(-40),
                        DateTimeOffset.UtcNow.AddDays(-1),
                        CreditSource.Purchase,
                        new CreditLotSnapshot("Paket", 1m)
                    )
                );
                await db.SaveChangesAsync();

                // The app's audit stamp dates every new row now: the scan and the render are left behind afterwards.
                await db.InventoryStocks.ExecuteUpdateAsync(set =>
                    set.SetProperty(s => s.Created, DateTimeOffset.UtcNow.AddHours(-2))
                );
                await db.AiStudioJobs.ExecuteUpdateAsync(set =>
                    set.SetProperty(j => j.Created, DateTimeOffset.UtcNow.AddHours(-1))
                );
            }
        );
    }

    /// <summary>A tenant with its ikas store connected, for the order panel's turn.</summary>
    private static async Task<int> OrderTenantAsync(IServiceProvider services)
    {
        var protector = services.GetRequiredService<ISecretProtector>();
        var tenant = await NewTenantAsync(services);
        await InTenantAsync(
            services,
            tenant,
            db =>
            {
                Connect(db, tenant, protector);
                return Task.CompletedTask;
            }
        );
        return tenant;
    }

    private static void Connect(ApplicationDbContext db, int tenant, ISecretProtector protector) =>
        db.MarketplaceConnections.Add(
            MarketplaceConnection.Create(
                MarketplaceChannel.Ikas,
                "client",
                protector.Protect("s_secret", MarketplaceConnection.SecretPurpose(tenant, MarketplaceChannel.Ikas)),
                DateTimeOffset.UtcNow
            )
        );

    private static async Task<int> NewTenantAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DataScopeHolder>().SetOnce(DataScope.Platform);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenant = new Domain.Tenants.Tenant { Name = $"Tenant {Guid.NewGuid():N}"[..20] };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    private static async Task InTenantAsync(
        IServiceProvider services,
        int tenant,
        Func<ApplicationDbContext, Task> seed
    )
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DataScopeHolder>().SetOnce(DataScope.Tenant(tenant));
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await seed(db);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// A database of the test's own on the fixture's server, with the app's tables and every migration marked applied,
    /// so the seeder, which migrates in Development, finds nothing to do. Dropped when the test ends.
    /// </summary>
    private static async Task<OwnDatabase> MarkedMigratedAsync(SqlServerFixture fixture)
    {
        var database = await OwnDatabase.FromModelAsync(fixture);
        try
        {
            await using var db = database.CreateContext(FakeCurrentUser.SuperAdmin());
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE [__EFMigrationsHistory] ([MigrationId] nvarchar(150) NOT NULL PRIMARY KEY, [ProductVersion] nvarchar(32) NOT NULL)"
            );
            foreach (var migration in db.Database.GetMigrations())
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO [__EFMigrationsHistory] VALUES ({migration}, {"10.0.0"})"
                );
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    /// <summary>Hangfire's client and recurring-job manager, keeping each job to be run by the test instead.</summary>
    private sealed class RecordingJobs : IBackgroundJobClient, IRecurringJobManager
    {
        private readonly ConcurrentQueue<Job> _waiting = new();
        private readonly HashSet<string> _seen = [];
        private int _registered;

        /// <summary>How many recurring registrations were made.</summary>
        public int Registered => _registered;

        /// <summary>The next job not yet run; each distinct call once, so a recurring job registered again is run once.</summary>
        public Job? Next()
        {
            while (_waiting.TryDequeue(out var job))
            {
                if (_seen.Add($"{job.Type.FullName}.{job.Method.Name}({string.Join(",", job.Args)})"))
                    return job;
            }

            return null;
        }

        public string Create(Job job, IState state)
        {
            _waiting.Enqueue(job);
            return Guid.NewGuid().ToString("N");
        }

        public bool ChangeState(string jobId, IState state, string expectedState) => true;

        public void AddOrUpdate(string recurringJobId, Job job, string cronExpression, RecurringJobOptions options)
        {
            Interlocked.Increment(ref _registered);
            _waiting.Enqueue(job);
        }

        public void Trigger(string recurringJobId) => throw new NotSupportedException();

        public void RemoveIfExists(string recurringJobId) => throw new NotSupportedException();
    }

    /// <summary>Keeps every exception logged, with the category that logged it.</summary>
    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public ConcurrentBag<(string Category, Exception Exception)> Exceptions { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Recorder(this, categoryName);

        public void Dispose() { }

        private sealed class Recorder(RecordingLoggerProvider provider, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter
            )
            {
                if (exception is not null)
                    provider.Exceptions.Add((category, exception));
            }
        }
    }

    /// <summary>
    /// Object storage that holds nothing: a batch delete finds every key already gone. The stranded render's cleanup
    /// deletes through it, which on the real port is a call to the shared bucket.
    /// </summary>
    private sealed class QuietStorage : IObjectStorage
    {
        public Task<ObjectBatchDeleteResult> DeleteManyAsync(
            IReadOnlyCollection<string> keys,
            CancellationToken cancellationToken
        ) => Task.FromResult(new ObjectBatchDeleteResult { Deleted = [.. keys], Failed = [] });

        public Task PutAsync(string key, Stream body, string contentType, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Stream> GetAsync(string key, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

        public string GetPresignedGetUrl(string key, TimeSpan ttl) => throw new NotSupportedException();
    }

    /// <summary>An ikas store with nothing in it: no product, no order.</summary>
    private sealed class QuietTenant : IIkasShopReader
    {
        public Task<Result<string>> GetMerchantIdAsync(
            IkasCredentials credentials,
            CancellationToken cancellationToken
        ) => Task.FromResult(Result.Success("merchant"));

        public Task<Result<IReadOnlyList<IkasCatalogProduct>>> ListProductsAsync(
            IkasCredentials credentials,
            CancellationToken cancellationToken
        ) => Task.FromResult(Result.Success<IReadOnlyList<IkasCatalogProduct>>([]));

        public Task<Result<IReadOnlyList<IkasTrackedOrder>>> ListOrdersChangedSinceAsync(
            IkasCredentials credentials,
            DateTimeOffset since,
            CancellationToken cancellationToken
        ) => Task.FromResult(Result.Success<IReadOnlyList<IkasTrackedOrder>>([]));
    }

    /// <summary>ikas as the invoicing run reads it, with nothing paid and nothing closed.</summary>
    private sealed class QuietIkas : IIkasClient
    {
        public Task<Result<IReadOnlyList<IkasOrderChange>>> ListPaidOrdersChangedSinceAsync(
            IkasCredentials credentials,
            DateTimeOffset since,
            CancellationToken cancellationToken
        ) => Task.FromResult(Result.Success<IReadOnlyList<IkasOrderChange>>([]));

        public Task<Result<IReadOnlyList<IkasOrderClosureSnapshot>>> ListOrdersChangedSinceAsync(
            IkasCredentials credentials,
            DateTimeOffset since,
            CancellationToken cancellationToken
        ) => Task.FromResult(Result.Success<IReadOnlyList<IkasOrderClosureSnapshot>>([]));

        public Task<Result<IkasInvoiceSource>> GetInvoiceSourceAsync(
            IkasCredentials credentials,
            string orderId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result> VerifyCredentialsAsync(
            string clientId,
            string clientSecret,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IkasOrderList>> ListOrdersAsync(
            IkasCredentials credentials,
            IkasOrderSearch search,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IkasOrderCountsDto>> CountOrdersAsync(
            IkasCredentials credentials,
            IkasOrderCountSearch search,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IkasOrderDetailDto>> GetOrderAsync(
            IkasCredentials credentials,
            string orderId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IkasInvoiceFile>> DownloadInvoiceAsync(
            IkasCredentials credentials,
            string orderId,
            string invoiceId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result> AddOrderInvoiceAsync(
            IkasCredentials credentials,
            IkasOrderInvoiceRecord invoice,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }
}
