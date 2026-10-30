using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using KuyumSmart.Application;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.Users.GetProfile;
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
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// The tenant filter is one equality, <c>TenantId = @shop</c>: a shop reads its own rows, and a scope that names no
/// shop — <c>None</c>, or the platform without <c>AcrossShops()</c> — reads no shop's. The accounts take the same
/// comparison on their nullable column, so the platform's own reads find the platform's accounts. And nothing that
/// runs with no request behind it reads before it has named its scope.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class FailClosedFilterTests(SqlServerFixture fixture)
{
    /// <summary>What reading an unset scope throws: the words the background entry points are checked for.</summary>
    private const string NoScope =
        "No data scope: set it in the request pipeline or run the work through IDataScopeRunner";

    /// <summary>The SQL a shop's read sends: the shop compared by equality, with nothing beside it that lifts it.</summary>
    [Fact]
    public void Tenant_filter_is_one_equality()
    {
        using var db = ModelOnlyContext.Create(DataScope.Shop(1));

        foreach (
            var sql in new[]
            {
                db.Products.ToQueryString(),
                db.TrackedOrders.ToQueryString(),
                ((IApplicationDbContext)db).Users.ToQueryString(),
            }
        )
        {
            Assert.Contains("[TenantId] = @", sql);
            Assert.DoesNotContain(" OR ", sql);
        }
    }

    /// <summary>Two shops have rows; a scope that names neither reads none of either, in any shop's table.</summary>
    [RequiresDockerFact]
    public async Task A_none_scope_reads_nothing()
    {
        var (shop, other) = await TwoStockedShopsAsync();
        try
        {
            await using var db = fixture.CreateContext(DataScope.None);

            foreach (var type in TenantEntityTypes(db))
                Assert.True(await CountAsync(db, type) == 0, $"{type.Name} read rows in the None scope");
        }
        finally
        {
            await ShopSeed.ClearShelvesAsync(fixture, shop, other);
        }
    }

    /// <summary>Every row a shop reads, in every shop's table and the accounts, is its own.</summary>
    [RequiresDockerFact]
    public async Task Shop_A_reads_none_of_shop_B()
    {
        var (shop, other) = await TwoStockedShopsAsync();
        await ShopSeed.UserAsync(fixture, shop, Roles.StoreStaff);
        await ShopSeed.UserAsync(fixture, other, Roles.StoreStaff);
        try
        {
            await using var db = fixture.CreateContext(DataScope.Shop(shop));

            foreach (var type in TenantEntityTypes(db))
            {
                var shops = await TenantIdsAsync(db, type);
                Assert.True(shops.All(id => id == shop), $"{type.Name} read shops {string.Join(", ", shops)}");
            }

            Assert.Equal([shop], await db.Users.Select(u => u.TenantId).Distinct().ToListAsync());
            Assert.Equal(2, await db.Products.CountAsync());
        }
        finally
        {
            await ShopSeed.ClearShelvesAsync(fixture, shop, other);
        }
    }

    /// <summary>The platform reads every shop's rows only by saying so; its plain read of a shop's table is empty.</summary>
    [RequiresDockerFact]
    public async Task A_platform_scope_without_AcrossShops_reads_nothing()
    {
        var (shop, other) = await TwoStockedShopsAsync();
        try
        {
            await using var db = fixture.CreateContext(DataScope.Platform);

            foreach (var type in TenantEntityTypes(db))
                Assert.True(await CountAsync(db, type) == 0, $"{type.Name} read rows in the platform scope");
        }
        finally
        {
            await ShopSeed.ClearShelvesAsync(fixture, shop, other);
        }
    }

    /// <summary>
    /// A SuperAdmin's request runs in the platform scope, where the accounts' filter reads <c>TenantId IS NULL</c>:
    /// their own account is one of those, so their profile loads.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_SuperAdmin_profile_loads()
    {
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin, "Ada", "Lovelace");
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Platform, IdentityHost.SessionOf(admin, Roles.SuperAdmin));
        var services = request.ServiceProvider;

        var profile = await new GetUserProfileQueryHandler(
            services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<IApplicationDbContext>(),
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<ISubscriptionStatusService>(),
            services.GetRequiredService<IIdentityDirectory>()
        ).Handle(new GetUserProfileQuery(), default);

        Assert.True(profile.IsSuccess, profile.IsFailure ? profile.Error.Code : null);
        Assert.Equal(
            (admin.Id, "Ada Lovelace", (int?)null),
            (profile.Value.Id, profile.Value.FullName, profile.Value.TenantId)
        );
        Assert.Equal([Roles.SuperAdmin], profile.Value.Roles);
    }

    /// <summary>
    /// The accounts' filter compares a nullable column with the scope's shop: the platform's null reads the platform's
    /// accounts, by <c>IS NULL</c>, and no shop's.
    /// </summary>
    [RequiresDockerFact]
    public async Task Users_query_in_platform_sees_platform_users()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var platform = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        var member = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        await using var db = fixture.CreateContext(DataScope.Platform);
        var users = ((IApplicationDbContext)db).Users;

        var read = await users.Select(u => new { u.Id, u.TenantId }).ToListAsync();

        Assert.Contains(read, u => u.Id == platform.Id);
        Assert.DoesNotContain(read, u => u.Id == member.Id);
        Assert.All(read, u => Assert.Null(u.TenantId));
        Assert.Contains("[TenantId] IS NULL", users.ToQueryString());
    }

    /// <summary>
    /// The startup seeder, every hosted service the app registers and every Hangfire job it schedules or queues, each
    /// resolved from the app's own wiring and run once: none reads the database before it has named its scope.
    /// </summary>
    /// <remarks>
    /// <para>On a database of its own in the container: the jobs act on every shop they find, so they find only the
    /// shops this test made, and the rows they write — rates, a freeze list, Hangfire's schema — go when it does.</para>
    /// <para>Hangfire's client and scheduler are recorders: what the keeper registers and what a job queues are run here,
    /// one at a time, as a worker would run them — each in a DI scope of its own, which the job's own data scope is not.
    /// Nothing outside is called: ikas, PayFlex and MASAK are doubles, and the rate feed is the app's sample.</para>
    /// <para>A hosted service catches and logs what its iteration throws, so the log is read as well as the throw.</para>
    /// </remarks>
    [RequiresDockerFact]
    public async Task Every_background_entry_point_establishes_a_scope()
    {
        await using var database = await OwnDatabase.CreateAsync(fixture);
        var log = new RecordingLoggerProvider();
        var jobs = new RecordingJobs();
        var (services, hosted) = AppServices(database.ConnectionString, log, jobs);
        await using var _ = services;
        var failures = new List<string>();

        await Attempt("DatabaseSeeder", () => DatabaseSeeder.SeedAsync(services), failures);
        await SeedShopsAsync(services);
        var orderShop = await OrderShopAsync(services);

        foreach (var type in hosted)
            await Attempt(type.Name, () => RunOnceAsync(services, type, jobs), failures);

        // The owner's "sync now": the order panel's turn, which the dispatch hands only to a shop whose plan has it.
        services.GetRequiredService<OrderTrackingSyncJob>().RunNow(orderShop);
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
            "InvoiceAutoIssueJob.RunShopAsync",
            "OrderTrackingSyncJob.DispatchAsync",
            "OrderTrackingSyncJob.RunShopAsync",
            "AiStudioRenderJob.RunAsync",
        ];
        failures.AddRange(expected.Where(name => !run.Contains(name)).Select(name => $"{name}: never ran"));
        failures.AddRange(
            log.Exceptions.Where(e => Carries(e.Exception, NoScope)).Select(e => $"{e.Category}: logged {e.Exception}")
        );
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
    }

    // ── The isolation matrix ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Two shops, each with pieces on a shelf of its own: rows of both in the products and stores.</summary>
    private async Task<(int Shop, int Other)> TwoStockedShopsAsync()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var other = await ShopSeed.ShopAsync(fixture);
        await ShopSeed.ProductsAsync(fixture, shop, 2);
        await ShopSeed.ProductsAsync(fixture, other, 1);
        return (shop, other);
    }

    /// <summary>Every shop's entity of the model: each <c>DbSet</c> of <see cref="IApplicationDbContext"/> and any other.</summary>
    private static IEnumerable<Type> TenantEntityTypes(ApplicationDbContext db) =>
        db
            .Model.GetEntityTypes()
            .Where(t => !t.IsOwned() && typeof(ITenantEntity).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType)
            .Distinct();

    private static Task<int> CountAsync(ApplicationDbContext db, Type type) =>
        (Task<int>)Generic(nameof(CountOfAsync), type).Invoke(null, [db])!;

    private static Task<List<int>> TenantIdsAsync(ApplicationDbContext db, Type type) =>
        (Task<List<int>>)Generic(nameof(TenantIdsOfAsync), type).Invoke(null, [db])!;

    private static MethodInfo Generic(string name, Type type) =>
        typeof(FailClosedFilterTests)
            .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type);

    private static Task<int> CountOfAsync<T>(ApplicationDbContext db)
        where T : class, ITenantEntity => db.Set<T>().CountAsync();

    private static Task<List<int>> TenantIdsOfAsync<T>(ApplicationDbContext db)
        where T : class, ITenantEntity => db.Set<T>().Select(e => e.TenantId).Distinct().ToListAsync();

    // ── The background entry points ─────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The app's wiring (<c>AddApplication</c>, <c>AddInfrastructure</c>) on
    /// <paramref name="connectionString"/>, as Development with background work on and the Api's own settings files;
    /// and the hosted services it registers of the app's own — Hangfire's own servers, which would run the jobs out of
    /// the test's sight, left out.
    /// </summary>
    /// <remarks>None of the <c>.env</c> secrets: the key that seals a shop's secrets, the render vendor's and the
    /// picture links' signing key are made up here.</remarks>
    private static (ServiceProvider Services, IReadOnlyList<Type> Hosted) AppServices(
        string connectionString,
        RecordingLoggerProvider log,
        RecordingJobs jobs
    )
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

        var ours = typeof(DataScopeHolder).Assembly;
        var hosted = services
            .Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType?.Assembly == ours)
            .Select(d => d.ImplementationType!)
            .ToList();

        services.AddSingleton<IBackgroundJobClient>(jobs);
        services.AddSingleton<IRecurringJobManager>(jobs);
        services.AddSingleton<IIkasClient>(new QuietIkas());
        services.AddSingleton<IIkasShopReader>(new QuietShop());
        services.AddSingleton<IPayFlexClient>(new FakePayFlex());
        services.AddSingleton<IFreezeListSource>(new FakeFreezeListSource { Answer = FakeFreezeListSource.List(3) });
        services.AddScoped<OrderTrackingSyncJob>();

        return (services.BuildServiceProvider(), hosted);
    }

    /// <summary>One iteration of <paramref name="type"/>, as the host would run it.</summary>
    private static async Task RunOnceAsync(IServiceProvider services, Type type, RecordingJobs jobs)
    {
        var service = ActivatorUtilities.CreateInstance(services, type);
        switch (service)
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
                    $"{type.Name} is a hosted service this test does not know how to run once"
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

    private static bool RatesWritten(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var rates = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ExchangeRates;
        return rates.Any();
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
    /// The shops the background work finds: one invoicing on its own, one with its ikas store for the order panel, a
    /// QR scan left open, a render never picked up, a lot of credits that lapsed.
    /// </summary>
    private static async Task SeedShopsAsync(IServiceProvider services)
    {
        var protector = services.GetRequiredService<ISecretProtector>();
        var invoicing = await NewShopAsync(services);
        await InShopAsync(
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

    /// <summary>A shop with its ikas store connected, for the order panel's turn.</summary>
    private static async Task<int> OrderShopAsync(IServiceProvider services)
    {
        var protector = services.GetRequiredService<ISecretProtector>();
        var shop = await NewShopAsync(services);
        await InShopAsync(
            services,
            shop,
            db =>
            {
                Connect(db, shop, protector);
                return Task.CompletedTask;
            }
        );
        return shop;
    }

    private static void Connect(ApplicationDbContext db, int shop, ISecretProtector protector) =>
        db.MarketplaceConnections.Add(
            MarketplaceConnection.Create(
                MarketplaceChannel.Ikas,
                "client",
                protector.Protect("s_secret", MarketplaceConnection.SecretPurpose(shop, MarketplaceChannel.Ikas)),
                DateTimeOffset.UtcNow
            )
        );

    private static async Task<int> NewShopAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DataScopeHolder>().Set(DataScope.Platform);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenant = new Domain.Tenants.Tenant { Name = $"Shop {Guid.NewGuid():N}"[..20] };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    private static async Task InShopAsync(IServiceProvider services, int shop, Func<ApplicationDbContext, Task> seed)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DataScopeHolder>().Set(DataScope.Shop(shop));
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await seed(db);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// A database of the test's own on the fixture's server, with the app's tables and every migration marked applied —
    /// so the seeder, which migrates in Development, finds nothing to do — dropped when the test ends.
    /// </summary>
    private sealed class OwnDatabase : IAsyncDisposable
    {
        private readonly string _master;
        private readonly string _name;

        private OwnDatabase(string master, string name, string connectionString)
        {
            _master = master;
            _name = name;
            ConnectionString = connectionString;
        }

        public string ConnectionString { get; }

        public static async Task<OwnDatabase> CreateAsync(SqlServerFixture fixture)
        {
            var name = $"EntryPoints{Guid.NewGuid():N}";
            var connectionString = new SqlConnectionStringBuilder(fixture.ConnectionString)
            {
                InitialCatalog = name,
            }.ConnectionString;
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString).Options;
            await using (var db = new ApplicationDbContext(options, TestDataScope.Of(DataScope.Platform)))
            {
                await db.Database.EnsureCreatedAsync();
                await db.Database.ExecuteSqlRawAsync(
                    "CREATE TABLE [__EFMigrationsHistory] ([MigrationId] nvarchar(150) NOT NULL PRIMARY KEY, [ProductVersion] nvarchar(32) NOT NULL)"
                );
                foreach (var migration in db.Database.GetMigrations())
                    await db.Database.ExecuteSqlAsync(
                        $"INSERT INTO [__EFMigrationsHistory] VALUES ({migration}, {"10.0.0"})"
                    );
            }

            return new OwnDatabase(fixture.ConnectionString, name, connectionString);
        }

        public async ValueTask DisposeAsync()
        {
            SqlConnection.ClearAllPools();
            await using var connection = new SqlConnection(_master);
            await connection.OpenAsync();
            await using var drop = connection.CreateCommand();
            drop.CommandText =
                $"ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_name}]";
            await drop.ExecuteNonQueryAsync();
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

    /// <summary>An ikas store with nothing in it: no product, no order.</summary>
    private sealed class QuietShop : IIkasShopReader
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
