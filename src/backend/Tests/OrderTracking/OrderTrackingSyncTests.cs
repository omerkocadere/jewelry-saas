using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.OrderTracking.Catalog.GetOrderCatalog;
using KuyumSmart.Application.OrderTracking.Catalog.GetOrderLineChoices;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.SetLineStage;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Setup.SetVariantMapping;
using KuyumSmart.Application.OrderTracking.Sync;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The web-shop sync against a real database: each web order taken in once, numbered with the typed ones, the tenant's
/// decisions kept through ikas's changes, and one tenant's orders never another's.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderTrackingSyncTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 15, 9, 0, 0, TimeSpan.Zero);

    private sealed class Store : IIkasShopReader
    {
        public List<IkasCatalogProduct> Products { get; } =
        [
            new(
                "p-1",
                "Aile Kolyesi ( 3 harfli )",
                "img-1",
                1859m,
                true,
                [
                    new IkasVariantType("Zincir Uzunluğu", ["40 cm", "50 cm", "60 cm", "70 cm"]),
                    new IkasVariantType("Tasarım Şablonu", ["1 Numaralı"]),
                ],
                "Harflerinizi ve 2 adet figür yazınız."
            ),
        ];

        public List<IkasTrackedOrder> Orders { get; } = [];

        /// <summary>Runs while ikas is being read — what the owner does in the meantime.</summary>
        public Func<Task>? WhileReading { get; set; }

        /// <summary>What ikas answers every call with instead, while set — a connection it refuses.</summary>
        public Error? Refusal { get; set; }

        /// <summary>What ikas answers the product list with instead, while set — the orders still come.</summary>
        public Error? ProductsFailure { get; set; }

        /// <summary>How many times ikas was asked anything.</summary>
        public int Calls { get; set; }

        public Task<Result<string>> GetMerchantIdAsync(
            IkasCredentials credentials,
            CancellationToken cancellationToken
        ) => Task.FromResult(Answer(() => Result.Success("merchant-1")));

        public Task<Result<IReadOnlyList<IkasCatalogProduct>>> ListProductsAsync(
            IkasCredentials credentials,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                Answer(() =>
                    ProductsFailure is { } failure
                        ? Result.Failure<IReadOnlyList<IkasCatalogProduct>>(failure)
                        : Result.Success<IReadOnlyList<IkasCatalogProduct>>([.. Products])
                )
            );

        public async Task<Result<IReadOnlyList<IkasTrackedOrder>>> ListOrdersChangedSinceAsync(
            IkasCredentials credentials,
            DateTimeOffset since,
            CancellationToken cancellationToken
        )
        {
            if (WhileReading is { } meanwhile)
                await meanwhile();
            return Answer(() => Result.Success<IReadOnlyList<IkasTrackedOrder>>([.. Orders]));
        }

        private Result<T> Answer<T>(Func<Result<T>> answer)
        {
            Calls++;
            return Refusal is { } refusal ? Result.Failure<T>(refusal) : answer();
        }
    }

    private sealed class Bus : IOrderArrivalBus
    {
        public List<OrderArrival> Published { get; } = [];

        public ChannelReader<OrderArrival> Subscribe(int tenantId) => throw new NotSupportedException();

        public void Unsubscribe(int tenantId, ChannelReader<OrderArrival> reader) => throw new NotSupportedException();

        public void Publish(int tenantId, OrderArrival arrival) => Published.Add(arrival);
    }

    private static IkasTrackedOrder WebOrder(
        string id,
        DateTimeOffset orderedAt,
        string size = "60 cm",
        string? tracking = null,
        DateTimeOffset? updatedAt = null
    ) =>
        new(
            id,
            $"10{id}",
            orderedAt,
            updatedAt,
            "CREATED",
            tracking is null ? "READY_FOR_SHIPMENT" : "FULFILLED",
            null,
            null,
            1,
            "Naz Çalışkan",
            "05377778899",
            "İstanbul",
            "Başakşehir",
            "Gül sk. 3",
            "CREDIT_CARD_ON_DELIVERY",
            0m,
            1859m,
            null,
            null,
            tracking is null ? null : "DHL eCommerce",
            tracking,
            null,
            tracking is null ? null : orderedAt.AddDays(1),
            [
                new IkasTrackedLine(
                    $"{id}-l",
                    "FULFILLED",
                    "p-1",
                    "Aile Kolyesi ( 3 harfli )",
                    "img-1",
                    1,
                    1859m,
                    [
                        new IkasVariantValue("Zincir Uzunluğu", size),
                        new IkasVariantValue("Tasarım Şablonu", "1 Numaralı"),
                    ],
                    [new IkasTextOption("Harflerinizi ve 2 adet figür yazınız.", "N K C 6 numara kalp")]
                ),
            ]
        );

    private async Task<FakeCurrentUser> ConnectedTenantAsync()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        db.MarketplaceConnections.Add(
            MarketplaceConnection.Create(
                MarketplaceChannel.Ikas,
                "client",
                TestSecretProtector.Instance.Protect(
                    "s_secret",
                    MarketplaceConnection.SecretPurpose(tenant.TenantId!.Value, MarketplaceChannel.Ikas)
                ),
                Now
            )
        );
        await db.SaveChangesAsync();
        return tenant;
    }

    /// <summary>A connected tenant whose owner has filed the two variant types its chain is sold in.</summary>
    private async Task<FakeCurrentUser> TenantWithFiledTypesAsync()
    {
        var tenant = await ConnectedTenantAsync();
        await using var owner = fixture.CreateContext(tenant);
        owner.VariantFieldMappings.Add(VariantFieldMapping.Create("Zincir Uzunluğu", LineField.Size));
        owner.VariantFieldMappings.Add(VariantFieldMapping.Create("Tasarım Şablonu", LineField.DesignTemplate));
        await owner.SaveChangesAsync();
        return tenant;
    }

    private static OrderTrackingSync Sync(
        ApplicationDbContext db,
        Store store,
        Bus bus,
        TenantModules modules = TenantModules.OrderTracking
    ) =>
        new(
            db,
            new IkasCredentialsReader(db, TestSecretProtector.Instance),
            store,
            new FixedSubscription(AccessLevel.Full, modules: modules),
            bus,
            new FixedTimeProvider(Now),
            NullLogger<OrderTrackingSync>.Instance
        );

    /// <summary>A tenant's turn runs in that tenant's own scope, as the job opens it, with no one signed in.</summary>
    private ApplicationDbContext JobContext(FakeCurrentUser tenant) =>
        fixture.CreateContext(DataScope.Tenant(tenant.TenantId!.Value));

    /// <summary>The dispatcher lists the tenants across the platform, in its scope.</summary>
    private ApplicationDbContext DispatchContext() => fixture.CreateContext(DataScope.Platform);

    /// <summary>
    /// A re-read the owner asks for while a turn is reading — a variant type filed anew — outlives that turn: the turn
    /// does not put its own checkpoint over it, so the next turn reads every order since the import date again.
    /// </summary>
    [RequiresDockerFact]
    public async Task AReReadAskedForDuringATurn_IsNotOverwrittenByIt()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        store.WhileReading = async () =>
        {
            await using var owner = fixture.CreateContext(tenant);
            (await owner.OrderTrackingSettings.SingleAsync()).RereadOrders();
            await owner.SaveChangesAsync();
        };
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        Assert.Null((await read.OrderTrackingSettings.SingleAsync()).OrdersCheckedUntil);
    }

    /// <summary>
    /// The same during a turn that began with no checkpoint — the first, or one a re-read started: the request writes
    /// null over null, and the turn still leaves the checkpoint unset.
    /// </summary>
    [RequiresDockerFact]
    public async Task AReReadAskedForDuringATurnWithNoCheckpoint_IsNotOverwrittenByIt()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));
        store.WhileReading = async () =>
        {
            await using var owner = fixture.CreateContext(tenant);
            (await owner.OrderTrackingSettings.SingleAsync()).RereadOrders();
            await owner.SaveChangesAsync();
        };

        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        Assert.Null((await read.OrderTrackingSettings.SingleAsync()).OrdersCheckedUntil);
    }

    /// <summary>
    /// A store whose app was removed from ikas: the turn stops the sync for the tenant, the schedule leaves the tenant
    /// out, and nothing asks ikas again until the store is connected anew — then the schedule takes it back.
    /// </summary>
    [RequiresDockerFact]
    public async Task AConnectionIkasRefuses_StopsTheSync_UntilTheStoreIsConnectedAgain()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store { Refusal = MarketplaceErrors.CredentialsRejected };
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using (var read = fixture.CreateContext(tenant))
            Assert.Equal(Now, (await read.OrderTrackingSettings.SingleAsync()).ConnectionRefusedAt);

        store.Calls = 0;
        await using (var db = DispatchContext())
            Assert.DoesNotContain(
                tenant.TenantId.Value,
                await Sync(db, store, new Bus()).TenantsAsync(CancellationToken.None)
            );
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);
        Assert.Equal(0, store.Calls);

        await using (var owner = fixture.CreateContext(tenant))
        {
            (await owner.OrderTrackingSettings.SingleAsync()).ConnectionRestored();
            await owner.SaveChangesAsync();
        }
        await using (var db = DispatchContext())
            Assert.Contains(
                tenant.TenantId.Value,
                await Sync(db, store, new Bus()).TenantsAsync(CancellationToken.None)
            );
    }

    /// <summary>ikas not answering is not a refusal: the next turn simply tries again.</summary>
    [RequiresDockerFact]
    public async Task IkasNotAnswering_LeavesTheSyncOn()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        store.Refusal = MarketplaceErrors.Unavailable;
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using (var read = fixture.CreateContext(tenant))
            Assert.Null((await read.OrderTrackingSettings.SingleAsync()).ConnectionRefusedAt);
        await using (var db = DispatchContext())
            Assert.Contains(
                tenant.TenantId.Value,
                await Sync(db, store, new Bus()).TenantsAsync(CancellationToken.None)
            );
    }

    /// <summary>
    /// An order for a product added in ikas since the last catalogue read, while the product list does not answer: the
    /// turn takes nothing in — the piece would keep no link to its product — and the next turn takes it, linked.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnOrderForANewProduct_WaitsForTheCatalogue()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        var order = WebOrder("a", Now.AddDays(-1));
        store.Orders.Add(order with { Lines = [order.Lines[0] with { ProductId = "p-2" }] });
        store.Products.Add(store.Products[0] with { Id = "p-2", Name = "Bileklik" });
        store.ProductsFailure = MarketplaceErrors.Unavailable;
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using (var read = fixture.CreateContext(tenant))
            Assert.False(await read.TrackedOrders.AnyAsync());

        store.ProductsFailure = null;
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using var after = fixture.CreateContext(tenant);
        var line = await after.TrackedOrders.SelectMany(o => o.Lines).SingleAsync();
        Assert.Equal(
            await after.OrderCatalogProducts.Where(p => p.ExternalProductId == "p-2").Select(p => p.Id).SingleAsync(),
            line.CatalogProductId
        );
    }

    /// <summary>A turn left alone moves the checkpoint to its own start.</summary>
    [RequiresDockerFact]
    public async Task ATurn_MovesTheCheckpointToItsStart()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));

        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        Assert.Equal(Now, (await read.OrderTrackingSettings.SingleAsync()).OrdersCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task TheFirstTurn_TakesTheCatalogue_AndTheOrdersSinceTheImportDate_InOrder()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        var bus = new Bus();
        store.Orders.Add(WebOrder("b", Now.AddDays(-1)));
        store.Orders.Add(WebOrder("a", Now.AddDays(-2)));
        store.Orders.Add(WebOrder("old", Now.AddDays(-45)));

        await using (var db = JobContext(tenant))
            await Sync(db, store, bus).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var orders = await read.TrackedOrders.Include(o => o.Lines).OrderBy(o => o.Number).ToListAsync();
        Assert.Equal(["a", "b"], orders.Select(o => o.ExternalOrderId));
        Assert.Equal([1, 2], orders.Select(o => o.Number));
        Assert.Equal(2, bus.Published.Count);

        var line = orders[0].Lines.Single();
        Assert.Equal(["60 cm"], line.ValuesOf(LineField.Size));
        Assert.Equal("N K C 6 numara kalp", line.Personalization);
        Assert.NotNull(line.CatalogProductId);

        // The catalogue came first and left the owner's filing as it was.
        var mappings = await read.VariantFieldMappings.ToDictionaryAsync(m => m.VariantTypeName, m => m.Field);
        Assert.Equal(LineField.Size, mappings["Zincir Uzunluğu"]);
        Assert.Equal(LineField.DesignTemplate, mappings["Tasarım Şablonu"]);
        Assert.Equal(["1 Numaralı"], line.ValuesOf(LineField.DesignTemplate));
    }

    /// <summary>
    /// A variant type nobody has filed fills no column, whatever its name says: "Zincir Uzunluğu" reads like a size, but
    /// the system does not guess for the tenant. Its value is kept on the line as an extra until the owner files the type.
    /// </summary>
    [RequiresDockerFact]
    public async Task AVariantTypeNobodyFiled_FillsNoColumn_AndItsValueIsKeptOnTheLine()
    {
        var tenant = await ConnectedTenantAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));

        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var mappings = await read.VariantFieldMappings.ToListAsync();
        Assert.All(mappings, m => Assert.Equal(LineField.Ignored, m.Field));
        Assert.Equal(
            ["Tasarım Şablonu", "Zincir Uzunluğu"],
            mappings.Select(m => m.VariantTypeName).OrderBy(n => n, StringComparer.Ordinal)
        );

        var line = (await read.TrackedOrders.Include(o => o.Lines).SingleAsync()).Lines.Single();
        Assert.Empty(line.ValuesOf(LineField.Size));
        Assert.Empty(line.ValuesOf(LineField.DesignTemplate));
        Assert.Contains(
            line.Choices,
            c => c.Field == LineField.Ignored && c.Option == "Zincir Uzunluğu" && c.Value == "60 cm"
        );
    }

    /// <summary>
    /// A live store held "STİL" and "Stil" as two variant types; the database's case-insensitive collation took them for
    /// one name and refused the whole turn. They are two types to ikas, so they are two mappings here.
    /// </summary>
    [RequiresDockerFact]
    public async Task VariantTypes_ThatDifferOnlyInCase_AreTwoMappings()
    {
        var tenant = await ConnectedTenantAsync();
        var store = new Store();
        store.Products.Add(
            new(
                "p-2",
                "Yüzük",
                "img-2",
                900m,
                true,
                [
                    new IkasVariantType("Stil", ["Düz"]),
                    new IkasVariantType("stil", ["Taşlı"]),
                    new IkasVariantType("STİL", ["Burgu"]),
                ],
                null
            )
        );

        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var names = await read.VariantFieldMappings.Select(m => m.VariantTypeName).ToListAsync();
        Assert.Contains("Stil", names);
        Assert.Contains("stil", names);
        Assert.Contains("STİL", names);
        Assert.True(await read.OrderCatalogProducts.AnyAsync(p => p.ExternalProductId == "p-2"));
    }

    [RequiresDockerFact]
    public async Task TheNextTurn_TakesIkassChanges_AndKeepsTheTenantsStage()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        var bus = new Bus();
        store.Orders.Add(WebOrder("a", Now.AddDays(-2)));
        await using (var db = JobContext(tenant))
            await Sync(db, store, bus).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        int orderId,
            lineId,
            stageId;
        await using (var db = fixture.CreateContext(tenant))
        {
            var stage = ProductionStage.Create("P18", 1, StageColor.Orange, true);
            db.ProductionStages.Add(stage);
            await db.SaveChangesAsync();
            var order = await db.TrackedOrders.Include(o => o.Lines).SingleAsync();
            (orderId, lineId, stageId) = (order.Id, order.Lines.Single().Id, stage.Id);
            var set = await new SetTrackedOrderLineStageCommandHandler(db, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderLineStageCommand(orderId, lineId, stageId),
                CancellationToken.None
            );
            Assert.True(set.IsSuccess);
        }

        store.Orders[0] = WebOrder("a", Now.AddDays(-2), size: "70 cm", tracking: "815962074690");
        await using (var db = JobContext(tenant))
            await Sync(db, store, bus).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var updated = await read.TrackedOrders.Include(o => o.Lines).SingleAsync();
        Assert.Equal(TrackedOrderStatus.Shipped, updated.Status);
        Assert.Equal("815962074690", updated.TrackingNumber);
        var line = updated.Lines.Single();
        Assert.Equal(lineId, line.Id);
        Assert.Equal(["70 cm"], line.ValuesOf(LineField.Size));
        Assert.Equal(stageId, line.ProductionStageId);
        Assert.Single(bus.Published);
    }

    /// <summary>
    /// ikas answering twice with the same order is no change. The order's history says "the web shop changed it" only
    /// when it did — a step written on every read would bury the ones that matter. Money is the trap: the database holds
    /// "1859.00" where the web shop's answer says "1859", and the order carries a value no field of the panel takes (kept
    /// as an extra option), the one part that goes through the database as JSON.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSameOrderTwice_LeavesNoStepInTheHistory()
    {
        var tenant = await ConnectedTenantAsync();
        var store = new Store();
        var order = WebOrder("a", Now.AddDays(-2));
        var line = order.Lines[0] with
        {
            VariantValues = [.. order.Lines[0].VariantValues, new IkasVariantValue("Hediye paketi", "Kutulu")],
        };
        store.Orders.Add(order with { Lines = [line] });

        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var steps = await read.TrackedOrders.Include(o => o.Events).SelectMany(o => o.Events).ToListAsync();
        Assert.Equal([TrackedOrderEventKind.Created], steps.Select(e => e.Kind));
    }

    /// <summary>
    /// A variant type filed under another column refiles the orders already here, but the web shop changed none of them:
    /// the same version read again moves the value and writes no "updated in the web shop" step.
    /// </summary>
    [RequiresDockerFact]
    public async Task AVariantTypeFiledAnew_RefilesTheOrder_WithoutAWebShopStep()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-2), updatedAt: Now.AddDays(-2)));
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using (var owner = fixture.CreateContext(tenant))
        {
            (await owner.VariantFieldMappings.SingleAsync(m => m.VariantTypeName == "Zincir Uzunluğu")).MapTo(
                LineField.Figure
            );
            (await owner.OrderTrackingSettings.SingleAsync()).RereadOrders();
            await owner.SaveChangesAsync();
        }
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.Include(o => o.Lines).Include(o => o.Events).SingleAsync();
        var piece = order.Lines.Single();
        Assert.Equal(
            ("60 cm", null),
            (piece.ValuesOf(LineField.Figure).Single(), piece.ValuesOf(LineField.Size).SingleOrDefault())
        );
        Assert.Equal([TrackedOrderEventKind.Created], order.Events.Select(e => e.Kind));
    }

    /// <summary>
    /// The same, for an order as a live store sends it: shipped and delivered, times to the millisecond, text with spaces at
    /// its ends or doubled inside, amounts the database rounds to the kuruş. Whatever the database or the cleaning of a text
    /// does to a value must not read as the web shop having changed it.
    /// </summary>
    [RequiresDockerFact]
    public async Task ADeliveredOrderAsALiveStoreSendsIt_IsNoChangeTheSecondTime()
    {
        var tenant = await ConnectedTenantAsync();
        var store = new Store();
        var live = WebOrder("a", Now.AddDays(-3), tracking: "815962074690");
        store.Orders.Add(
            live with
            {
                OrderedAt = Now.AddDays(-3).AddMilliseconds(789),
                ShippedAt = Now.AddDays(-2).AddMilliseconds(456),
                DeliveredAt = Now.AddDays(-1).AddMilliseconds(123),
                PackageStatus = "DELIVERED",
                GiftNote = "  İyi ki varsın  ",
                CustomerNote = "Kapıya bırakmayın ",
                AddressLine = "Gül  sk.   3  D:4 ",
                TrackingLink = "https://kargotakip.dhlecommerce.com.tr/?takipNo=815962074690",
                ShippingFee = 59.995m,
                Total = 1918.995m,
            }
        );

        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var steps = await read.TrackedOrders.SelectMany(o => o.Events).ToListAsync();
        Assert.Equal([TrackedOrderEventKind.Created], steps.Select(e => e.Kind));
    }

    /// <summary>A typed order and a web order share one sequence: the tenant's numbers never collide.</summary>
    [RequiresDockerFact]
    public async Task ATypedOrder_TakesTheNextNumberAfterTheWebOnes()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        var bus = new Bus();
        store.Orders.Add(WebOrder("a", Now.AddDays(-2)));
        await using (var db = JobContext(tenant))
            await Sync(db, store, bus).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var write = fixture.CreateContext(tenant);
        var product = await write.OrderCatalogProducts.SingleAsync();
        var created = await new CreateTrackedOrderCommandHandler(
            write,
            tenant,
            bus,
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(
            new CreateTrackedOrderCommand
            {
                CustomerName = "Ayşe Yılmaz",
                Phone = "0532 123 45 67",
                City = "istanbul",
                District = "AVCILAR",
                AddressLine = "Merkez Mah. Fırın Sok. No:5",
                Lines =
                [
                    new TrackedOrderLineRequest(
                        null,
                        product.Id,
                        1,
                        1859m,
                        "A B",
                        [new(LineField.Size, "Zincir Uzunluğu", "50 cm")],
                        false
                    ),
                ],
            },
            CancellationToken.None
        );

        Assert.True(created.IsSuccess);
        var order = await write.TrackedOrders.SingleAsync(o => o.Id == created.Value);
        Assert.Equal(2, order.Number);
        Assert.Equal(("İstanbul", "Avcılar", "+905321234567"), (order.City, order.District, order.Phone));
    }

    /// <summary>
    /// A chain length the product is not sold in cannot be typed: the form is told which ones it is, on the list it came
    /// from.
    /// </summary>
    [RequiresDockerFact]
    public async Task AValueTheProductIsNotSoldIn_IsRefused_OnItsChoice()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var write = fixture.CreateContext(tenant);
        var product = await write.OrderCatalogProducts.SingleAsync();
        var created = await new CreateTrackedOrderCommandHandler(
            write,
            tenant,
            new Bus(),
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(
            new CreateTrackedOrderCommand
            {
                CustomerName = "Ayşe Yılmaz",
                Phone = "05321234567",
                City = "İstanbul",
                District = "Avcılar",
                AddressLine = "Merkez Mah.",
                Lines =
                [
                    new TrackedOrderLineRequest(
                        null,
                        product.Id,
                        1,
                        1859m,
                        "A B",
                        [new(LineField.Size, "Zincir Uzunluğu", "45 cm")],
                        false
                    ),
                ],
            },
            CancellationToken.None
        );

        Assert.True(created.IsFailure);
        Assert.Equal(["Lines[0].Choices[0].Value"], created.Error.ValidationErrors!.Keys);
        Assert.Equal(
            ["Validation.OrderTracking.Value.NotOffered"],
            created.Error.ValidationErrors["Lines[0].Choices[0].Value"]
        );
        Assert.Empty(await write.TrackedOrders.ToListAsync());
    }

    /// <summary>Çok Charmlı Eş Kolyesi: a first and a second charm, each with its own list, and a chain type.</summary>
    private static IkasCatalogProduct CharmNecklace() =>
        new(
            "p-2",
            "Çok Charmlı Eş Kolyesi",
            "img-2",
            1499m,
            true,
            [
                new IkasVariantType("1. CHARM", ["NAZAR", "KALP", "GÖZ"]),
                new IkasVariantType("2. CHARM", ["NAZAR", "KALP", "AY"]),
                new IkasVariantType("Zincir Çeşidi", ["Forse ( İNCE ) Zincir", "Singapur ( KALIN ) Zincir"]),
            ],
            null
        );

    /// <summary>A tenant selling the charm necklace too, its two charm options filed under Figür.</summary>
    private async Task<(FakeCurrentUser Tenant, Store Store)> CharmTenantAsync(params IkasCatalogProduct[] products)
    {
        var tenant = await TenantWithFiledTypesAsync();
        await using (var owner = fixture.CreateContext(tenant))
        {
            owner.VariantFieldMappings.AddRange(
                VariantFieldMapping.Create("1. CHARM", LineField.Figure),
                VariantFieldMapping.Create("2. CHARM", LineField.Figure),
                VariantFieldMapping.Create("Zincir Çeşidi", LineField.ChainType)
            );
            await owner.SaveChangesAsync();
        }
        var store = new Store();
        store.Products.AddRange(products.Length == 0 ? [CharmNecklace()] : products);
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);
        return (tenant, store);
    }

    private async Task<Result<int>> TypeAsync(FakeCurrentUser tenant, TrackedOrderLineRequest line)
    {
        await using var write = fixture.CreateContext(tenant);
        return await new CreateTrackedOrderCommandHandler(
            write,
            tenant,
            new Bus(),
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(Typed(0, null, null) with { Lines = [line] }, CancellationToken.None);
    }

    private static TrackedOrderLineRequest CharmPiece(int productId, params (string? Option, string Value)[] figures) =>
        new(
            null,
            productId,
            1,
            1499m,
            "A B",
            [.. figures.Select(f => new TrackedOrderLineChoiceRequest(LineField.Figure, f.Option, f.Value))],
            false
        );

    /// <summary>The one refusal a typed piece met: the choice it is on, and what it says.</summary>
    private static (string Key, string Message) RefusalOf(Result typed)
    {
        var (key, messages) = Assert.Single(typed.Error.ValidationErrors!);
        return (key, Assert.Single(messages));
    }

    /// <summary>
    /// Each charm is picked from its own option's list: AY is a second charm only, GÖZ a first only, and a piece takes
    /// one charm an option — saved, the two stay two figures under their options. The form is told which list is wrong:
    /// the second charm, never both.
    /// </summary>
    [RequiresDockerFact]
    public async Task TwoCharms_AreTakenEachFromItsOwnList()
    {
        var (tenant, _) = await CharmTenantAsync();
        int productId;
        await using (var read = fixture.CreateContext(tenant))
            productId = (await read.OrderCatalogProducts.SingleAsync(p => p.ExternalProductId == "p-2")).Id;

        var taken = await TypeAsync(tenant, CharmPiece(productId, ("1. CHARM", "GÖZ"), ("2. CHARM", "AY")));
        var firstAsTheSecond = await TypeAsync(
            tenant,
            CharmPiece(productId, ("1. CHARM", "NAZAR"), ("2. CHARM", "GÖZ"))
        );
        var twoFirsts = await TypeAsync(tenant, CharmPiece(productId, ("1. CHARM", "NAZAR"), ("1. CHARM", "KALP")));
        var unknownOption = await TypeAsync(tenant, CharmPiece(productId, ("3. CHARM", "NAZAR")));
        var noOption = await TypeAsync(tenant, CharmPiece(productId, (null, "NAZAR")));

        Assert.True(taken.IsSuccess);
        Assert.Equal(
            ("Lines[0].Choices[1].Value", "Validation.OrderTracking.Value.NotOffered"),
            RefusalOf(firstAsTheSecond)
        );
        Assert.Equal(
            ("Lines[0].Choices[1].Value", "Validation.OrderTracking.Choice.OnePerOption"),
            RefusalOf(twoFirsts)
        );
        Assert.Equal(
            ("Lines[0].Choices[0].Value", "Validation.OrderTracking.Value.NotOffered"),
            RefusalOf(unknownOption)
        );
        Assert.Equal(("Lines[0].Choices[0].Value", "Validation.OrderTracking.Value.NotOffered"), RefusalOf(noOption));
        await using var check = fixture.CreateContext(tenant);
        var line = (await check.TrackedOrders.Include(o => o.Lines).SingleAsync()).Lines.Single();
        Assert.Equal(
            [new LineChoice(LineField.Figure, "1. CHARM", "GÖZ"), new LineChoice(LineField.Figure, "2. CHARM", "AY")],
            line.ChoicesInOrder()
        );
    }

    /// <summary>
    /// A value for a column the product has no option in is refused: the form draws no box there, so it could only be a
    /// value no screen shows. The Aile Kolyesi has a length and no chain type, and no figure.
    /// </summary>
    [RequiresDockerFact]
    public async Task AValueForAColumnTheProductHasNoOptionIn_IsRefused()
    {
        var tenant = await TenantWithFiledTypesAsync();
        await using (var db = JobContext(tenant))
            await Sync(db, new Store(), new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);
        int productId;
        await using (var read = fixture.CreateContext(tenant))
            productId = (await read.OrderCatalogProducts.SingleAsync()).Id;

        var necklace = Typed(productId, null, "50 cm").Lines[0];
        var chain = await TypeAsync(
            tenant,
            necklace with
            {
                Choices = [new(LineField.ChainType, "Zincir Çeşidi", "Forse"), .. necklace.Choices ?? []],
            }
        );
        var figure = await TypeAsync(tenant, CharmPiece(productId, ("Figür Çeşitleri", "Kalp")));

        Assert.Equal(("Lines[0].Choices[0].Value", "Validation.OrderTracking.Value.NotSold"), RefusalOf(chain));
        Assert.Equal(("Lines[0].Choices[0].Value", "Validation.OrderTracking.Value.NotSold"), RefusalOf(figure));
    }

    /// <summary>
    /// A web order's two charms come in as two figures, and the list finds the order by either one; the piece filters
    /// hold on one piece, so the necklace's own chain type is asked of the necklace.
    /// </summary>
    [RequiresDockerFact]
    public async Task AWebOrdersTwoCharms_AreFoundByEither()
    {
        var (tenant, store) = await CharmTenantAsync();
        var order = WebOrder("a", Now.AddDays(-1));
        store.Orders.Add(
            order with
            {
                Lines =
                [
                    order.Lines[0] with
                    {
                        Id = "a-2",
                        ProductId = "p-2",
                        Name = "Çok Charmlı Eş Kolyesi",
                        VariantValues =
                        [
                            new IkasVariantValue("1. CHARM", "NAZAR"),
                            new IkasVariantValue("2. CHARM", "AY"),
                            new IkasVariantValue("Zincir Çeşidi", "Forse ( İNCE ) Zincir"),
                        ],
                    },
                ],
            }
        );
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var list = new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now));
        async Task<int> Count(GetTrackedOrdersQuery query) =>
            (await list.Handle(query, CancellationToken.None)).Value.TotalCount;

        Assert.Equal(1, await Count(new() { Figure = "NAZAR" }));
        Assert.Equal(1, await Count(new() { Figure = "AY" }));
        Assert.Equal(0, await Count(new() { Figure = "KALP" }));
        Assert.Equal(1, await Count(new() { Figure = "AY", ChainType = "Forse ( İNCE ) Zincir" }));
        Assert.Equal(0, await Count(new() { Figure = "AY", ChainType = "Singapur ( KALIN ) Zincir" }));
    }

    /// <summary>
    /// The list's chain, size and figure filters offer the web shop's own values — every product's, or the one product's
    /// the list is narrowed to — sizes by their number.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheFilterChoices_AreTheWebShopsValues()
    {
        var (tenant, _) = await CharmTenantAsync();
        await using var read = fixture.CreateContext(tenant);
        var charm = (await read.OrderCatalogProducts.SingleAsync(p => p.ExternalProductId == "p-2")).Id;
        var handler = new GetOrderLineChoicesQueryHandler(read);

        var all = (await handler.Handle(new GetOrderLineChoicesQuery(), CancellationToken.None)).Value;
        var one = (
            await handler.Handle(new GetOrderLineChoicesQuery { ProductId = charm }, CancellationToken.None)
        ).Value;

        Assert.Equal(["40 cm", "50 cm", "60 cm", "70 cm"], all.Sizes);
        Assert.Equal(["Forse ( İNCE ) Zincir", "Singapur ( KALIN ) Zincir"], all.ChainTypes);
        Assert.Equal(["AY", "GÖZ", "KALP", "NAZAR"], all.Figures);
        Assert.Empty(one.Sizes);
        Assert.Equal(["AY", "GÖZ", "KALP", "NAZAR"], one.Figures);
    }

    /// <summary>
    /// The filter list shows a figure once however the web shop spells it: ikas's "BÜYÜK  KALP" under a first charm and
    /// "BÜYÜK KALP" under a second are one entry, and "Kalp" in one product and "KALP" in another are one entry too, the
    /// spelling first met. A product's own list is no different.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheFilterChoices_AreOneSpellingEach()
    {
        var (tenant, _) = await CharmTenantAsync(
            new IkasCatalogProduct(
                "p-3",
                "Büyük Charmlı Kolye",
                "img-3",
                1499m,
                true,
                [
                    new IkasVariantType("1. CHARM", ["BÜYÜK  KALP", "Kalp", "NAZAR"]),
                    new IkasVariantType("2. CHARM", ["BÜYÜK KALP", "AY"]),
                ],
                null
            ),
            new IkasCatalogProduct(
                "p-4",
                "Kalpli Kolye",
                "img-4",
                1299m,
                true,
                [new IkasVariantType("1. CHARM", ["KALP", "kalp", "GÖZ"])],
                null
            )
        );
        await using var read = fixture.CreateContext(tenant);
        var second = (await read.OrderCatalogProducts.SingleAsync(p => p.ExternalProductId == "p-4")).Id;
        var handler = new GetOrderLineChoicesQueryHandler(read);

        var all = (await handler.Handle(new GetOrderLineChoicesQuery(), CancellationToken.None)).Value;
        var one = (
            await handler.Handle(new GetOrderLineChoicesQuery { ProductId = second }, CancellationToken.None)
        ).Value;

        Assert.Equal(["AY", "BÜYÜK KALP", "GÖZ", "Kalp", "NAZAR"], all.Figures);
        Assert.Equal(["GÖZ", "KALP"], one.Figures);
    }

    /// <summary>
    /// The plating filter offers what a piece can hold: a product's own web-shop colours, and for a product the web shop
    /// sells in none the tenant's own list — in the one spelling a piece stores it, "Rodyum  beyaz rodaj" as "Rodyum beyaz
    /// rodaj". Narrowed to a product, the list is that product's alone.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePlatingChoices_AreTheProductsColours_OrTheTenantsListWhereItHasNone()
    {
        var (tenant, _) = await CharmTenantAsync(
            CharmNecklace(),
            new IkasCatalogProduct(
                "p-5",
                "Renkli Kolye",
                "img-5",
                1299m,
                true,
                [new IkasVariantType("Kaplama Rengi", ["GOLD", "ROSE", "GÜMÜŞ"])],
                null
            )
        );
        await using (var owner = fixture.CreateContext(tenant))
        {
            // The sync filed the option as it met it, under no column; the owner maps it to Kaplama.
            (await owner.VariantFieldMappings.SingleAsync(m => m.VariantTypeName == "Kaplama Rengi")).MapTo(
                LineField.Plating
            );
            (await owner.OrderTrackingSettings.SingleAsync()).SetChoices(
                ["Rodyum  beyaz rodaj", "14K altın 0,10 mikron"],
                [],
                OrderTrackingSettings.DefaultDuplicateWindowDays
            );
            await owner.SaveChangesAsync();
        }
        await using var read = fixture.CreateContext(tenant);
        var charm = (await read.OrderCatalogProducts.SingleAsync(p => p.ExternalProductId == "p-2")).Id;
        var coloured = (await read.OrderCatalogProducts.SingleAsync(p => p.ExternalProductId == "p-5")).Id;
        var handler = new GetOrderLineChoicesQueryHandler(read);

        var all = (await handler.Handle(new GetOrderLineChoicesQuery(), CancellationToken.None)).Value;
        var ofCharm = (
            await handler.Handle(new GetOrderLineChoicesQuery { ProductId = charm }, CancellationToken.None)
        ).Value;
        var ofColoured = (
            await handler.Handle(new GetOrderLineChoicesQuery { ProductId = coloured }, CancellationToken.None)
        ).Value;

        Assert.Equal(["14K altın 0,10 mikron", "GOLD", "GÜMÜŞ", "Rodyum beyaz rodaj", "ROSE"], all.Platings);
        Assert.Equal(["14K altın 0,10 mikron", "Rodyum beyaz rodaj"], ofCharm.Platings);
        Assert.Equal(["GOLD", "GÜMÜŞ", "ROSE"], ofColoured.Platings);
    }

    /// <summary>
    /// The web shop stops selling the 50 cm chain after the order was taken: the order can still be changed — its
    /// address fixed — with the piece as the customer ordered it, but no piece can be moved onto the retired length.
    /// </summary>
    [RequiresDockerFact]
    public async Task AValueNoLongerSold_StaysOnTheLineThatHadIt_ButIsNotPickedAnew()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        int orderId;
        await using (var write = fixture.CreateContext(tenant))
        {
            var product = await write.OrderCatalogProducts.SingleAsync();
            var created = await new CreateTrackedOrderCommandHandler(
                write,
                tenant,
                new Bus(),
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(Typed(product.Id, null, "50 cm"), CancellationToken.None);
            orderId = created.Value;
        }

        store.Products[0] = store.Products[0] with
        {
            Variants = [new IkasVariantType("Zincir Uzunluğu", ["40 cm", "60 cm", "70 cm"])],
        };
        await using (var owner = fixture.CreateContext(tenant))
        {
            (await owner.OrderTrackingSettings.SingleAsync()).AskForCatalog();
            await owner.SaveChangesAsync();
        }
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using var edit = fixture.CreateContext(tenant);
        var line = (await edit.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId)).Lines.Single();
        var handler = new UpdateTrackedOrderCommandHandler(edit, new FakeLocalizer(), new FixedTimeProvider(Now));

        var kept = await handler.Handle(
            Changed(orderId, Typed(line.CatalogProductId!.Value, line.Id, "50 cm")),
            default
        );
        var moved = await handler.Handle(Changed(orderId, Typed(line.CatalogProductId.Value, null, "50 cm")), default);

        Assert.True(kept.IsSuccess);
        Assert.Equal(("Lines[0].Choices[0].Value", "Validation.OrderTracking.Value.NotOffered"), RefusalOf(moved));
    }

    /// <summary>
    /// The web shop renames the product after a typed order was taken: fixing the order's address keeps the piece as it
    /// was taken, and the history names only the address.
    /// </summary>
    [RequiresDockerFact]
    public async Task AProductRenamedSince_LeavesAnEditedTypedOrderAsItWasTaken()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        int orderId;
        await using (var write = fixture.CreateContext(tenant))
        {
            var product = await write.OrderCatalogProducts.SingleAsync();
            var created = await new CreateTrackedOrderCommandHandler(
                write,
                tenant,
                new Bus(),
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(Typed(product.Id, null, "50 cm"), CancellationToken.None);
            orderId = created.Value;
        }

        store.Products[0] = store.Products[0] with { Name = "Aile Kolyesi Yeni", MainImageId = "img-2" };
        await using (var owner = fixture.CreateContext(tenant))
        {
            (await owner.OrderTrackingSettings.SingleAsync()).AskForCatalog();
            await owner.SaveChangesAsync();
        }
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using (var edit = fixture.CreateContext(tenant))
        {
            var line = (
                await edit.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId)
            ).Lines.Single();
            var edited = await new UpdateTrackedOrderCommandHandler(
                edit,
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(Changed(orderId, Typed(line.CatalogProductId!.Value, line.Id, "50 cm")), default);
            Assert.True(edited.IsSuccess);
        }

        await using var read = fixture.CreateContext(tenant);
        var order = await read
            .TrackedOrders.Include(o => o.Lines)
            .Include(o => o.Events)
            .SingleAsync(o => o.Id == orderId);
        Assert.Equal(
            ("Aile Kolyesi ( 3 harfli )", "img-1"),
            (order.Lines.Single().ProductName, order.Lines.Single().ImageId)
        );
        Assert.Equal("Address", order.Events.Single(e => e.Kind == TrackedOrderEventKind.Edited).Detail);
    }

    private static CreateTrackedOrderCommand Typed(int productId, int? lineId, string? size) =>
        new()
        {
            CustomerName = "Ayşe Yılmaz",
            Phone = "05321234567",
            City = "İstanbul",
            District = "Avcılar",
            AddressLine = "Merkez Mah.",
            Lines =
            [
                new TrackedOrderLineRequest(
                    lineId,
                    productId,
                    1,
                    1859m,
                    "A B",
                    [new(LineField.Size, "Zincir Uzunluğu", size)],
                    false
                ),
            ],
        };

    /// <summary>The same form sent as an edit of the order, with the address fixed.</summary>
    private static UpdateTrackedOrderCommand Changed(int orderId, CreateTrackedOrderCommand form) =>
        new()
        {
            Id = orderId,
            CustomerName = form.CustomerName,
            Phone = form.Phone,
            City = form.City,
            District = form.District,
            AddressLine = "Yeni Mah. 5",
            Lines = form.Lines,
        };

    /// <summary>
    /// A blank box is no choice: a first charm left empty, a chain not picked, a size and a plating the necklace has no
    /// box for — none is refused, none is kept. The form sends one entry a list, blanks included, so a wrong second charm
    /// after an empty first is still told on the second list.
    /// </summary>
    [RequiresDockerFact]
    public async Task ABlankChoice_IsNoChoice()
    {
        var (tenant, _) = await CharmTenantAsync();
        int productId;
        await using (var read = fixture.CreateContext(tenant))
            productId = (await read.OrderCatalogProducts.SingleAsync(p => p.ExternalProductId == "p-2")).Id;

        var blanks = await TypeAsync(
            tenant,
            CharmPiece(productId) with
            {
                Choices =
                [
                    new(LineField.Figure, "1. CHARM", ""),
                    new(LineField.Figure, "2. CHARM", "AY"),
                    new(LineField.ChainType, "Zincir Çeşidi", "  "),
                    new(LineField.Size, null, ""),
                    new(LineField.Plating, null, null),
                ],
            }
        );
        var wrongAfterABlank = await TypeAsync(tenant, CharmPiece(productId, ("1. CHARM", ""), ("2. CHARM", "GÖZ")));

        Assert.True(blanks.IsSuccess);
        Assert.Equal(
            ("Lines[0].Choices[1].Value", "Validation.OrderTracking.Value.NotOffered"),
            RefusalOf(wrongAfterABlank)
        );
        await using var check = fixture.CreateContext(tenant);
        var line = (await check.TrackedOrders.Include(o => o.Lines).SingleAsync()).Lines.Single();
        Assert.Equal([new LineChoice(LineField.Figure, "2. CHARM", "AY")], line.ChoicesInOrder());
    }

    /// <summary>The catalogue is searched word by word: "aile 3" finds "Aile Kolyesi ( 3 harfli )".</summary>
    [RequiresDockerFact]
    public async Task TheCatalogue_IsSearchedWordByWord()
    {
        var tenant = await ConnectedTenantAsync();
        await using (var db = JobContext(tenant))
            await Sync(db, new Store(), new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var handler = new GetOrderCatalogQueryHandler(read);
        Assert.Single(
            (await handler.Handle(new GetOrderCatalogQuery { SearchTerm = "aile 3" }, CancellationToken.None))
                .Value
                .Items
        );
        Assert.Single(
            (await handler.Handle(new GetOrderCatalogQuery { SearchTerm = "3 harfli" }, CancellationToken.None))
                .Value
                .Items
        );
        Assert.Empty(
            (await handler.Handle(new GetOrderCatalogQuery { SearchTerm = "aile 4" }, CancellationToken.None))
                .Value
                .Items
        );
    }

    /// <summary>A typed order of the customer ikas's order "a" belongs to — Naz Çalışkan, the same phone and name.</summary>
    private async Task<int> TypeForNurAsync(FakeCurrentUser tenant)
    {
        await using var write = fixture.CreateContext(tenant);
        var productId = (await write.OrderCatalogProducts.SingleAsync(p => p.ExternalProductId == "p-1")).Id;
        var typed = await new CreateTrackedOrderCommandHandler(
            write,
            tenant,
            new Bus(),
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(
            Typed(productId, null, "60 cm") with { CustomerName = "Naz Çalışkan", Phone = "05377778899" },
            CancellationToken.None
        );
        Assert.True(typed.IsSuccess);
        return typed.Value;
    }

    private async Task<int> CustomerCountAsync(FakeCurrentUser tenant, int orderId)
    {
        await using var read = fixture.CreateContext(tenant);
        return (await read.TrackedOrders.SingleAsync(o => o.Id == orderId)).CustomerOrderCount;
    }

    /// <summary>
    /// A web order ikas cancels was no purchase: the typed order after it is its customer's first, and the turn that takes
    /// the cancel in counts it so — the panel's own cancel does the same, but ikas's reaches the panel only here.
    /// </summary>
    [RequiresDockerFact]
    public async Task AWebOrderIkasCancels_CountsNoOneAfterIt()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-3)));
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);
        var typed = await TypeForNurAsync(tenant);
        Assert.Equal(2, await CustomerCountAsync(tenant, typed));

        store.Orders[0] = store.Orders[0] with { Status = "CANCELLED", UpdatedAt = Now };
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        Assert.Equal(1, await CustomerCountAsync(tenant, typed));
    }

    /// <summary>
    /// A web order that reaches the panel after the customer's typed one, though it was placed before it, is the
    /// customer's first: the typed order is the second once the turn has taken it in.
    /// </summary>
    [RequiresDockerFact]
    public async Task AWebOrderTakenInLate_IsCountedBeforeTheTypedOrderAfterIt()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);
        var typed = await TypeForNurAsync(tenant);
        Assert.Equal(1, await CustomerCountAsync(tenant, typed));

        store.Orders.Add(WebOrder("a", Now.AddDays(-3)));
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        Assert.Equal(2, await CustomerCountAsync(tenant, typed));
    }

    [RequiresDockerFact]
    public async Task OneTenantsOrders_AreNeverAnothers()
    {
        var tenant = await ConnectedTenantAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        var other = FakeCurrentUser.ATenant();
        await using var read = fixture.CreateContext(other);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery(),
            CancellationToken.None
        );

        Assert.Empty(page.Value.Items);
    }

    /// <summary>The list finds the order by the letters on its piece, however they are typed, and by its phone when asked.</summary>
    [RequiresDockerFact]
    public async Task TheList_FindsAnOrderByItsLetters()
    {
        var tenant = await ConnectedTenantAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var handler = new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now));
        foreach (var typed in new[] { "nkc", "N, K, C", "6 numara", "Çalışkan", "caliskan" })
        {
            var page = await handler.Handle(new GetTrackedOrdersQuery { SearchTerm = typed }, CancellationToken.None);
            Assert.Single(page.Value.Items);
        }

        foreach (var typed in new[] { "0537 777", "+90537" })
        {
            var page = await handler.Handle(
                new GetTrackedOrdersQuery { SearchTerm = typed, SearchIn = OrderSearchScope.Phone },
                CancellationToken.None
            );
            Assert.Single(page.Value.Items);
        }

        var none = await handler.Handle(new GetTrackedOrdersQuery { SearchTerm = "xyz" }, CancellationToken.None);
        Assert.Empty(none.Value.Items);
    }

    [RequiresDockerFact]
    public async Task ATenantWithoutThePanel_IsNotSynced()
    {
        var tenant = await ConnectedTenantAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));

        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus(), TenantModules.Marketplace)
                .RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        Assert.Empty(await read.TrackedOrders.ToListAsync());
    }

    /// <summary>
    /// A turn re-reads every order ikas lists, changed or not: one it did not change says nothing to the tenant's open
    /// pages, and one that brings a change — a tracking number — says that order changed.
    /// </summary>
    [RequiresDockerFact]
    public async Task ATurn_SaysOnlyTheOrdersIkasChanged()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("1", Now.AddHours(-2)));
        store.Orders.Add(WebOrder("2", Now.AddHours(-1)));
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        var changes = new OrderChangesTests.Bus();
        await using (
            var db = fixture.CreateContext(DataScope.Tenant(tenant.TenantId.Value), new OrderChangeInterceptor(changes))
        )
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);
        Assert.Empty(changes.Published);

        store.Orders[0] = WebOrder("1", Now.AddHours(-2), tracking: "TR123", updatedAt: Now);
        await using (
            var db = fixture.CreateContext(DataScope.Tenant(tenant.TenantId.Value), new OrderChangeInterceptor(changes))
        )
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var shipped = await read.TrackedOrders.SingleAsync(o => o.ExternalOrderNumber == "101");
        var published = Assert.Single(changes.Published);
        Assert.Equal(tenant.TenantId, published.TenantId);
        Assert.Equal([shipped.Id], published.Change.OrderIds);
    }

    /// <summary>What a context's saves were about to write, read the moment each save begins.</summary>
    private sealed class Writes : SaveChangesInterceptor
    {
        public int Saves { get; private set; }

        public List<string> Pending { get; } = [];

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Saves++;
            Pending.AddRange(
                eventData
                    .Context!.ChangeTracker.Entries()
                    .Where(e => e.State != EntityState.Unchanged)
                    .Select(e => $"{e.Metadata.ClrType.Name} {e.State}")
            );
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    /// <summary>
    /// The sync re-reads every order ikas lists, each turn. One ikas did not change — two charms, a value ikas spaces
    /// its own way, an option nobody filed — leaves its save nothing to write, and says nothing to the tenant's open pages.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnUnchangedReRead_WritesNothing()
    {
        var (tenant, store) = await CharmTenantAsync();
        var order = WebOrder("a", Now.AddDays(-1));
        store.Orders.Add(
            order with
            {
                Lines =
                [
                    order.Lines[0] with
                    {
                        ProductId = "p-2",
                        Name = "Çok Charmlı Eş Kolyesi",
                        VariantValues =
                        [
                            new IkasVariantValue("1. CHARM", "NAZAR"),
                            new IkasVariantValue("2. CHARM", " KALP  "),
                            new IkasVariantValue("Zincir Çeşidi", "Singapur  ( KALIN ) Zincir"),
                            new IkasVariantValue("Hediye paketi", "Kutulu"),
                        ],
                    },
                ],
            }
        );
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        var writes = new Writes();
        var changes = new OrderChangesTests.Bus();
        await using (
            var db = fixture.CreateContext(
                DataScope.Tenant(tenant.TenantId.Value),
                writes,
                new OrderChangeInterceptor(changes)
            )
        )
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        Assert.NotEqual(0, writes.Saves);
        Assert.Empty(writes.Pending);
        Assert.Empty(changes.Published);
        await using var read = fixture.CreateContext(tenant);
        var line = (await read.TrackedOrders.Include(o => o.Lines).SingleAsync()).Lines.Single();
        Assert.Equal(
            [
                new LineChoice(LineField.Figure, "1. CHARM", "NAZAR"),
                new LineChoice(LineField.Figure, "2. CHARM", "KALP"),
                new LineChoice(LineField.ChainType, "Zincir Çeşidi", "Singapur ( KALIN ) Zincir"),
                new LineChoice(LineField.Ignored, "Hediye paketi", "Kutulu"),
            ],
            line.ChoicesInOrder()
        );
    }

    /// <summary>
    /// A web order's piece holds an option no column takes ("Hediye paketi") and a length the web shop has stopped
    /// selling since — a new piece is refused it. The edit form sends the option back never — it is the web shop's, not
    /// the form's — and the length as the piece holds it: the save goes through, and the piece keeps both.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnEdit_KeepsTheHeldIgnoredOptions_AndARetiredValue()
    {
        var tenant = await TenantWithFiledTypesAsync();
        var store = new Store();
        var order = WebOrder("a", Now.AddDays(-1), size: "50 cm");
        store.Orders.Add(
            order with
            {
                Lines =
                [
                    order.Lines[0] with
                    {
                        VariantValues =
                        [
                            .. order.Lines[0].VariantValues,
                            new IkasVariantValue("Hediye paketi", "Kutulu"),
                        ],
                    },
                ],
            }
        );
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        store.Products[0] = store.Products[0] with
        {
            Variants =
            [
                new IkasVariantType("Zincir Uzunluğu", ["40 cm", "60 cm", "70 cm"]),
                new IkasVariantType("Tasarım Şablonu", ["1 Numaralı"]),
            ],
        };
        await using (var owner = fixture.CreateContext(tenant))
        {
            (await owner.OrderTrackingSettings.SingleAsync()).AskForCatalog();
            await owner.SaveChangesAsync();
        }
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId.Value, CancellationToken.None);

        UpdateTrackedOrderCommand form;
        await using (var seen = fixture.CreateContext(tenant))
        {
            var held = await seen.TrackedOrders.AsNoTracking().Include(o => o.Lines).SingleAsync();
            var line = held.Lines.Single();
            form = new UpdateTrackedOrderCommand
            {
                Id = held.Id,
                CustomerName = held.CustomerName,
                Phone = held.Phone,
                City = held.City,
                District = held.District,
                AddressLine = "Yeni Mah. 5",
                PaymentMethod = held.PaymentMethod,
                ShippingFee = held.ShippingFee,
                GiftNote = held.GiftNote,
                Lines =
                [
                    new TrackedOrderLineRequest(
                        line.Id,
                        line.CatalogProductId,
                        line.Quantity,
                        line.UnitPrice,
                        line.Personalization,
                        [
                            new(LineField.Size, "Zincir Uzunluğu", "50 cm"),
                            new(LineField.DesignTemplate, "Tasarım Şablonu", "1 Numaralı"),
                        ],
                        false
                    ),
                ],
            };
        }

        // The length is retired: the same piece sent as a new one, which holds nothing yet, may not pick it.
        await using (var edit = fixture.CreateContext(tenant))
        {
            var asNew = await new UpdateTrackedOrderCommandHandler(
                edit,
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(form with { Lines = [form.Lines[0] with { Id = null }] }, CancellationToken.None);
            Assert.Equal(("Lines[0].Choices[0].Value", "Validation.OrderTracking.Value.NotOffered"), RefusalOf(asNew));
        }

        await using (var edit = fixture.CreateContext(tenant))
        {
            var edited = await new UpdateTrackedOrderCommandHandler(
                edit,
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(form, CancellationToken.None);
            Assert.True(edited.IsSuccess);
        }

        await using var read = fixture.CreateContext(tenant);
        var piece = (await read.TrackedOrders.Include(o => o.Lines).SingleAsync()).Lines.Single();
        Assert.Equal(
            [
                new LineChoice(LineField.Size, "Zincir Uzunluğu", "50 cm"),
                new LineChoice(LineField.DesignTemplate, "Tasarım Şablonu", "1 Numaralı"),
                new LineChoice(LineField.Ignored, "Hediye paketi", "Kutulu"),
            ],
            piece.ChoicesInOrder()
        );
    }

    private sealed class Scheduler : IOrderTrackingSyncScheduler
    {
        public List<int> Asked { get; } = [];

        public void RunNow(int tenantId) => Asked.Add(tenantId);
    }

    /// <summary>A typed order of the bangle, its size kept as it came with a web piece: in no column.</summary>
    private static TrackedOrder Bangle(int number) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddDays(-1),
                new OrderCustomer("Ayşe Yılmaz", "+905321234567", "İstanbul", "Avcılar", "Merkez Mah."),
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CashOnDelivery,
                0m,
                null,
                [
                    new OrderLineDraft(
                        null,
                        "p-3",
                        "Kelepçe Bilezik",
                        null,
                        1,
                        2400m,
                        new LineAttributes("A", [new(LineField.Ignored, "Bilezik Ölçüsü", "17 cm")])
                    ),
                ],
                1,
                Now
            )
            .Value;

    /// <summary>
    /// A tenant selling a bangle in sizes, the size type met first and filed nowhere. A web order the tenant marked
    /// "Güncellendi" — which no re-read refiles — and a typed order each hold the bangle's size in no column; so does
    /// an order of another tenant.
    /// </summary>
    private async Task<(FakeCurrentUser Tenant, int[] OrderIds, FakeCurrentUser Other)> BangleTenantAsync()
    {
        var tenant = await ConnectedTenantAsync();
        var store = new Store();
        store.Products.Add(
            new(
                "p-3",
                "Kelepçe Bilezik",
                "img-3",
                2400m,
                true,
                [new IkasVariantType("Bilezik Ölçüsü", ["16 cm", "17 cm", "18 cm"])],
                null
            )
        );
        var order = WebOrder("a", Now.AddDays(-1));
        store.Orders.Add(
            order with
            {
                Lines =
                [
                    order.Lines[0] with
                    {
                        ProductId = "p-3",
                        Name = "Kelepçe Bilezik",
                        VariantValues = [new IkasVariantValue("Bilezik Ölçüsü", "17 cm")],
                    },
                ],
            }
        );
        await using (var db = JobContext(tenant))
            await Sync(db, store, new Bus()).RunAsync(tenant.TenantId!.Value, CancellationToken.None);

        int[] orderIds;
        await using (var owner = fixture.CreateContext(tenant))
        {
            var web = await owner.TrackedOrders.SingleAsync();
            Assert.True(web.SetMarkedUpdated(true, Now).IsSuccess);
            var typed = Bangle(number: 2);
            owner.TrackedOrders.Add(typed);
            await owner.SaveChangesAsync();
            orderIds = [web.Id, typed.Id];
        }

        var other = FakeCurrentUser.ATenant();
        await using (var theirs = fixture.CreateContext(other))
        {
            theirs.TrackedOrders.Add(Bangle(number: 1));
            await theirs.SaveChangesAsync();
        }
        return (tenant, orderIds, other);
    }

    /// <summary>What a filing said to the tenant's open pages, and whether it asked for the sync.</summary>
    private sealed record Filed(List<(int TenantId, OrdersChanged Change)> Said, List<int> Synced);

    /// <summary>The owner files a variant type under a column, as the setup screen does.</summary>
    private async Task<Filed> FileAsync(FakeCurrentUser tenant, string type, LineField field)
    {
        var scheduler = new Scheduler();
        var changes = new OrderChangesTests.Bus();
        await using var owner = fixture.CreateContext(tenant);
        var mappingId = (await owner.VariantFieldMappings.SingleAsync(m => m.VariantTypeName == type)).Id;
        var filed = await new SetVariantMappingCommandHandler(
            owner,
            tenant,
            scheduler,
            changes,
            new FixedTimeProvider(Now)
        ).Handle(new SetVariantMappingCommand(mappingId, field), CancellationToken.None);
        Assert.True(filed.IsSuccess);
        return new Filed(changes.Published, scheduler.Asked);
    }

    /// <summary>The column every stored bangle size of a tenant is read in.</summary>
    private async Task<List<LineField>> SizeFieldsAsync(FakeCurrentUser tenant)
    {
        await using var read = fixture.CreateContext(tenant);
        return await read
            .TrackedOrderLineChoices.Where(c => c.Option == "Bilezik Ölçüsü")
            .Select(c => c.Field)
            .ToListAsync();
    }

    /// <summary>The one change a filing said: to the tenant, the orders whose stored values moved.</summary>
    private static void AssertSaid(Filed filed, FakeCurrentUser tenant, int[] orderIds)
    {
        var (tenantId, change) = Assert.Single(filed.Said);
        Assert.Equal(tenant.TenantId, tenantId);
        Assert.Equal(orderIds.Order(), change.OrderIds.Order());
        Assert.Equal([tenant.TenantId!.Value], filed.Synced);
    }

    /// <summary>
    /// The owner files the bangle's size under Boy / ölçü: every stored size of it moves there — the marked web order's
    /// and the typed order's, which no re-read refiles — and the size filter finds both orders. Another tenant's
    /// choices under the same option name stay where they are. The tenant's open pages are told those two orders
    /// changed, as a save would tell them. Filed back under no column, the sizes move back, told again.
    /// </summary>
    [RequiresDockerFact]
    public async Task AMappingChange_MovesEveryStoredChoiceOfTheOption()
    {
        var (tenant, orderIds, other) = await BangleTenantAsync();

        var filed = await FileAsync(tenant, "Bilezik Ölçüsü", LineField.Size);

        Assert.Equal([LineField.Size, LineField.Size], await SizeFieldsAsync(tenant));
        Assert.Equal([LineField.Ignored], await SizeFieldsAsync(other));
        AssertSaid(filed, tenant, orderIds);
        await using (var read = fixture.CreateContext(tenant))
        {
            var found = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
                new GetTrackedOrdersQuery { Size = "17 cm" },
                CancellationToken.None
            );
            Assert.Equal(orderIds.Order(), found.Value.Items.Select(o => o.Id).Order());
        }

        var back = await FileAsync(tenant, "Bilezik Ölçüsü", LineField.Ignored);

        Assert.Equal([LineField.Ignored, LineField.Ignored], await SizeFieldsAsync(tenant));
        AssertSaid(back, tenant, orderIds);
    }

    /// <summary>
    /// A type no stored piece holds — the chain length of a necklace nobody ordered yet — moves no value: the web orders
    /// are still read again, and no open page is told of a change that did not happen. Nor is one when the type is
    /// filed where it already is, which asks for nothing at all.
    /// </summary>
    [RequiresDockerFact]
    public async Task AMappingChangeThatMovesNoValue_SaysNothing()
    {
        var (tenant, _, _) = await BangleTenantAsync();

        var filed = await FileAsync(tenant, "Zincir Uzunluğu", LineField.Size);
        var again = await FileAsync(tenant, "Zincir Uzunluğu", LineField.Size);

        Assert.Empty(filed.Said);
        Assert.Equal([tenant.TenantId!.Value], filed.Synced);
        Assert.Empty(again.Said);
        Assert.Empty(again.Synced);
    }

    /// <summary>
    /// Filed under the letters, the bangle's size is no letters: those are a piece's own text, so a stored size is kept
    /// in no column — never a choice of the letters' column, which no screen reads.
    /// </summary>
    [RequiresDockerFact]
    public async Task AMappingToTheLetters_KeepsTheStoredChoicesInNoColumn()
    {
        var (tenant, orderIds, _) = await BangleTenantAsync();
        await FileAsync(tenant, "Bilezik Ölçüsü", LineField.Size);
        Assert.Equal([LineField.Size, LineField.Size], await SizeFieldsAsync(tenant));

        var filed = await FileAsync(tenant, "Bilezik Ölçüsü", LineField.Personalization);

        Assert.Equal([LineField.Ignored, LineField.Ignored], await SizeFieldsAsync(tenant));
        AssertSaid(filed, tenant, orderIds);
    }
}
