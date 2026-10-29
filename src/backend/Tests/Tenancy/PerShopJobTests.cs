using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Hangfire;
using Hangfire.SqlServer;
using KuyumSmart.Application;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.Background;
using KuyumSmart.Infrastructure.Services.Invoicing;
using KuyumSmart.Tests.Invoicing;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// The order sync and the automatic invoicing run each shop's turn in that shop's own data scope: the tenant filter
/// alone says whose rows a turn reads and changes, and the save stamps what it adds with the shop.
/// </summary>
/// <remarks>
/// Each turn is run through its Hangfire job, as the schedule runs it — the shop's lock taken on the fixture's
/// database, the work resolved from a container wired as the app's — and every statement it sends is read back.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class PerShopJobTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 15, 9, 0, 0, TimeSpan.Zero);

    /// <summary>When the invoicing shops switched their run on: their first checkpoint, until a turn moves it.</summary>
    private static readonly DateTimeOffset SwitchedOn = Now.AddHours(-1);

    /// <summary>
    /// The other shop took ikas order "a" in first; this shop's store answers with an "a" of its own. The turn takes in
    /// a new order of this shop's, stamped with it, and leaves every row of the other shop's as it was — read through
    /// the filter alone, with no ignore and no hand-written shop beside it.
    /// </summary>
    [RequiresDockerFact]
    public async Task Order_sync_reads_and_writes_only_the_shop_it_runs_for()
    {
        var store = new ShopReader();
        var spy = new StatementSpy();
        await using var services = Services(spy, store);
        var job = new OrderTrackingSyncJob(
            services.GetRequiredService<IDataScopeRunner>(),
            Storage(),
            new BackgroundJobClient(Storage()),
            NullLogger<OrderTrackingSyncJob>.Instance
        );
        var shop = await ConnectedShopAsync();
        var other = await ConnectedShopAsync();

        store.Orders = [WebOrder("a", "Deniz Kaya")];
        await job.RunShopAsync(other, CancellationToken.None);
        var before = await OrderRowsOfAsync(other);

        spy.Clear();
        store.Orders = [WebOrder("a", "Naz Çalışkan")];
        await job.RunShopAsync(shop, CancellationToken.None);

        Assert.Equal(before, await OrderRowsOfAsync(other));

        // Each found in the shop's scope: the save stamped every row the turn added — the order's piece too — with it.
        await using (var read = fixture.CreateContext(DataScope.Shop(shop)))
        {
            var taken = await read.TrackedOrders.AsNoTracking().Include(o => o.Lines).SingleAsync();
            Assert.Equal(("a", "Naz Çalışkan", 1), (taken.ExternalOrderId, taken.CustomerName, taken.Number));
            Assert.Single(taken.Lines);
            Assert.True(await read.OrderTrackingSettings.AnyAsync());
            Assert.True(await read.OrderCatalogProducts.AnyAsync());
            Assert.True(await read.VariantFieldMappings.AnyAsync());
        }

        AssertEveryReadFilteredTo(
            shop,
            spy.Sent,
            "OrderTrackingSettings",
            "MarketplaceConnections",
            "OrderCatalogProducts",
            "VariantFieldMappings",
            "TrackedOrders"
        );
        AssertNoShopWrittenByHand(spy.Sent);
    }

    /// <summary>
    /// Two shops with their run on: one shop's turn moves its own checkpoint and not the other's, every statement of it
    /// read through the filter set to that shop — and the other's turn, after it, through the filter set to the other.
    /// </summary>
    /// <remarks>
    /// The settings are read with the shop named as well (<c>InvoicingSettingsOf</c>), the door the platform admin
    /// reads them through too: the name is checked to be the turn's own shop.
    /// </remarks>
    [RequiresDockerFact]
    public async Task Auto_issue_runs_each_shop_in_its_own_scope()
    {
        var spy = new StatementSpy();
        await using var services = Services(spy, new ShopReader());
        var job = new InvoiceAutoIssueJob(
            services.GetRequiredService<IDataScopeRunner>(),
            Storage(),
            new BackgroundJobClient(Storage()),
            Options.Create(new InvoicingOptions()),
            NullLogger<InvoiceAutoIssueJob>.Instance
        );
        var shop = await InvoicingShopAsync();
        var other = await InvoicingShopAsync();

        spy.Clear();
        await job.RunShopAsync(shop, CancellationToken.None);

        Assert.Equal(Now, await CheckpointOfAsync(shop));
        Assert.Equal(SwitchedOn, await CheckpointOfAsync(other));
        AssertEveryReadFilteredTo(shop, spy.Sent, "InvoicingSettings", "Invoices", "MarketplaceConnections");

        spy.Clear();
        await job.RunShopAsync(other, CancellationToken.None);

        Assert.Equal(Now, await CheckpointOfAsync(other));
        AssertEveryReadFilteredTo(other, spy.Sent, "InvoicingSettings", "Invoices", "MarketplaceConnections");
    }

    /// <summary>
    /// Every shop's table a statement reads or changes by a query is narrowed by the tenant filter, and every shop the
    /// statements name is <paramref name="shop"/>: no ignore lifted the filter, nothing reached another shop's rows.
    /// <paramref name="read"/> are tables the turn must have read, so a turn that read nothing never passes.
    /// </summary>
    private void AssertEveryReadFilteredTo(int shop, IReadOnlyList<SentStatement> sent, params string[] read)
    {
        using var model = fixture.CreateContext(DataScope.Shop(shop));
        var tenantTables = model
            .Model.GetEntityTypes()
            .Where(t => typeof(ITenantEntity).IsAssignableFrom(t.ClrType))
            .Select(t => t.GetTableName())
            .ToHashSet();

        var queried = new HashSet<string>();
        foreach (var statement in sent)
        {
            foreach (Match source in QueriedTable.Matches(statement.Sql))
            {
                var table = source.Groups["table"].Value;
                if (!tenantTables.Contains(table))
                    continue;

                queried.Add(table);
                var alias = Regex.Escape(source.Groups["alias"].Value);
                Assert.True(
                    Regex.IsMatch(statement.Sql, $@"\[{alias}\]\.\[TenantId\] = @{FilterParameter}\w+"),
                    $"[{table}] read without the tenant filter:\n{statement.Sql}"
                );
            }

            foreach (Match comparison in TenantComparison.Matches(statement.Sql))
                Assert.Equal(shop, statement.Parameters[comparison.Groups["parameter"].Value]);
        }

        Assert.Superset(read.ToHashSet(), queried);
    }

    /// <summary><c>TenantId</c> is compared with the filter's value alone: no shop is written by hand.</summary>
    private static void AssertNoShopWrittenByHand(IReadOnlyList<SentStatement> sent)
    {
        foreach (var statement in sent)
        {
            foreach (Match comparison in TenantComparison.Matches(statement.Sql))
            {
                var parameter = comparison.Groups["parameter"].Value;
                Assert.True(
                    parameter.StartsWith(FilterParameter, StringComparison.Ordinal),
                    $"TenantId compared with @{parameter}, not the filter:\n{statement.Sql}"
                );
            }
        }
    }

    /// <summary>How EF names the parameters of a global query filter.</summary>
    private const string FilterParameter = "ef_filter__";

    /// <summary>A table a statement reads: <c>FROM [Invoices] AS [i]</c>, or the same after a <c>JOIN</c>.</summary>
    private static readonly Regex QueriedTable = new(@"(?:FROM|JOIN) \[(?<table>\w+)\] AS \[(?<alias>\w+)\]");

    private static readonly Regex TenantComparison = new(@"\[TenantId\] = @(?<parameter>\w+)");

    /// <summary>
    /// The work as the app wires it (<see cref="DependencyInjection.AddApplication"/>), on the fixture's database, with
    /// the spy on every context and a double for each outside service.
    /// </summary>
    private ServiceProvider Services(StatementSpy spy, ShopReader store) =>
        FixtureServices.Create(
            fixture,
            services =>
            {
                services.AddApplication();
                services.AddSingleton<IInterceptor>(spy);
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(Now));
                services.AddSingleton<ISecretProtector>(TestSecretProtector.Instance);
                services.AddSingleton<ISubscriptionStatusService>(
                    new FixedSubscription(
                        AccessLevel.Full,
                        modules: TenantModules.Marketplace | TenantModules.OrderTracking
                    )
                );
                services.AddSingleton<IIkasShopReader>(store);
                services.AddSingleton<IOrderArrivalBus>(new NoArrivals());
                services.AddSingleton<IIkasClient>(new QuietIkas());
                services.AddSingleton<IPayFlexClient>(new FakePayFlex());
                services.AddSingleton<IDemoInvoiceRenderer>(new RecordingRenderer());
                services.AddScoped<IInvoiceLock>(p => new SqlInvoiceLock(p.GetRequiredService<ApplicationDbContext>()));
                services.AddSingleton(Options.Create(new InvoicingOptions()));
                services.AddScoped<IUserManager>(p => new RoleQueries(p.GetRequiredService<ApplicationDbContext>()));
                services.AddSingleton<INotificationEventBus>(new NoNotifications());
            }
        );

    /// <summary>
    /// Hangfire's storage on the fixture's database, for the shop's lock alone: <c>sp_getapplock</c> needs no table, so
    /// no schema is installed.
    /// </summary>
    private SqlServerStorage Storage() =>
        new(fixture.ConnectionString, new SqlServerStorageOptions { PrepareSchemaIfNecessary = false });

    /// <summary>A shop of its own with its ikas store connected.</summary>
    private async Task<int> ConnectedShopAsync()
    {
        var shop = FakeCurrentUser.AShop().TenantId!.Value;
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
        db.MarketplaceConnections.Add(
            MarketplaceConnection.Create(
                MarketplaceChannel.Ikas,
                "client",
                TestSecretProtector.Instance.Protect(
                    "s_secret",
                    MarketplaceConnection.SecretPurpose(shop, MarketplaceChannel.Ikas)
                ),
                Now
            )
        );
        await db.SaveChangesAsync();
        return shop;
    }

    /// <summary>A connected shop in the demo, its automatic run switched on at <see cref="SwitchedOn"/>.</summary>
    private async Task<int> InvoicingShopAsync()
    {
        var shop = await ConnectedShopAsync();
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
        var settings = InvoicingTestData.Settings();
        Assert.True(settings.SetAutoIssue(true, SwitchedOn).IsSuccess);
        db.InvoicingSettings.Add(settings);
        await db.SaveChangesAsync();
        return shop;
    }

    private async Task<DateTimeOffset?> CheckpointOfAsync(int shop)
    {
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
        return (await db.InvoicingSettings.AsNoTracking().SingleAsync()).AutoIssueCheckedUntil;
    }

    /// <summary>Everything the sync keeps for the shop, as one text to compare.</summary>
    private async Task<string> OrderRowsOfAsync(int shop)
    {
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
        var settings = await db
            .OrderTrackingSettings.AsNoTracking()
            .Select(s => new
            {
                s.TenantId,
                s.OrdersCheckedUntil,
                s.CatalogSyncedAt,
                s.MerchantId,
                s.RereadRequests,
            })
            .SingleAsync();
        var orders = await db
            .TrackedOrders.AsNoTracking()
            .OrderBy(o => o.Id)
            .Select(o => new
            {
                o.Id,
                o.TenantId,
                o.Number,
                o.ExternalOrderId,
                o.CustomerName,
                Lines = o.Lines.Count,
            })
            .ToListAsync();
        var products = await db
            .OrderCatalogProducts.AsNoTracking()
            .OrderBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.TenantId,
                p.ExternalProductId,
            })
            .ToListAsync();
        var mappings = await db
            .VariantFieldMappings.AsNoTracking()
            .OrderBy(m => m.Id)
            .Select(m => new
            {
                m.Id,
                m.TenantId,
                m.VariantTypeName,
                m.Field,
            })
            .ToListAsync();
        Assert.NotEmpty(orders);
        return JsonSerializer.Serialize(
            new
            {
                settings,
                orders,
                products,
                mappings,
            }
        );
    }

    private static IkasTrackedOrder WebOrder(string id, string recipient) =>
        new(
            id,
            $"10{id}",
            Now.AddDays(-1),
            Now.AddHours(-1),
            "CREATED",
            "READY_FOR_SHIPMENT",
            null,
            null,
            1,
            recipient,
            "05377778899",
            "İstanbul",
            "Başakşehir",
            "Gül sk. 3",
            "CREDIT_CARD_ON_DELIVERY",
            0m,
            1859m,
            null,
            null,
            null,
            null,
            null,
            null,
            [
                new IkasTrackedLine(
                    $"{id}-l",
                    "FULFILLED",
                    "p-1",
                    "Aile Kolyesi",
                    "img-1",
                    1,
                    1859m,
                    [new IkasVariantValue("Zincir Uzunluğu", "60 cm")],
                    []
                ),
            ]
        );

    /// <summary>The shop's ikas store as the order sync reads it: one product, and the orders it is given.</summary>
    private sealed class ShopReader : IIkasShopReader
    {
        public IReadOnlyList<IkasTrackedOrder> Orders { get; set; } = [];

        public Task<Result<string>> GetMerchantIdAsync(
            IkasCredentials credentials,
            CancellationToken cancellationToken
        ) => Task.FromResult(Result.Success("merchant-1"));

        public Task<Result<IReadOnlyList<IkasCatalogProduct>>> ListProductsAsync(
            IkasCredentials credentials,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                Result.Success<IReadOnlyList<IkasCatalogProduct>>([
                    new IkasCatalogProduct(
                        "p-1",
                        "Aile Kolyesi",
                        "img-1",
                        1859m,
                        true,
                        [new IkasVariantType("Zincir Uzunluğu", ["50 cm", "60 cm"])],
                        null
                    ),
                ])
            );

        public Task<Result<IReadOnlyList<IkasTrackedOrder>>> ListOrdersChangedSinceAsync(
            IkasCredentials credentials,
            DateTimeOffset since,
            CancellationToken cancellationToken
        ) => Task.FromResult(Result.Success(Orders));
    }

    /// <summary>ikas as the invoicing run reads it: nothing paid or closed since the last look.</summary>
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

        public Task<Result<IkasInvoiceSource>> GetInvoiceSourceAsync(
            IkasCredentials credentials,
            string orderId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result> AddOrderInvoiceAsync(
            IkasCredentials credentials,
            IkasOrderInvoiceRecord invoice,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }

    private sealed class NoArrivals : IOrderArrivalBus
    {
        public ChannelReader<OrderArrival> Subscribe(int tenantId) => throw new NotSupportedException();

        public void Unsubscribe(int tenantId, ChannelReader<OrderArrival> reader) => throw new NotSupportedException();

        public void Publish(int tenantId, OrderArrival arrival) { }
    }

    private sealed class NoNotifications : INotificationEventBus
    {
        public ChannelReader<NotificationSseEvent> Subscribe(int userId) => throw new NotSupportedException();

        public void Unsubscribe(int userId, ChannelReader<NotificationSseEvent> reader) =>
            throw new NotSupportedException();

        public void Publish(int userId, NotificationSseEvent evt) { }
    }
}
