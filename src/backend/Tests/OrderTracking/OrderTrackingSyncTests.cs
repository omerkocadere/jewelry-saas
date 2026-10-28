using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.OrderTracking.Catalog.GetOrderCatalog;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.SetLineStage;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Sync;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The web-shop sync against a real database: each web order taken in once, numbered with the typed ones, the shop's
/// decisions kept through ikas's changes, and one shop's orders never another's.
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

    private async Task<FakeCurrentUser> ConnectedShopAsync()
    {
        var shop = FakeCurrentUser.AShop();
        await using var db = fixture.CreateContext(shop);
        db.MarketplaceConnections.Add(
            MarketplaceConnection.Create(
                MarketplaceChannel.Ikas,
                "client",
                TestSecretProtector.Instance.Protect(
                    "s_secret",
                    MarketplaceConnection.SecretPurpose(shop.TenantId!.Value, MarketplaceChannel.Ikas)
                ),
                Now
            )
        );
        await db.SaveChangesAsync();
        return shop;
    }

    /// <summary>A connected shop whose owner has filed the two variant types its chain is sold in.</summary>
    private async Task<FakeCurrentUser> ShopWithFiledTypesAsync()
    {
        var shop = await ConnectedShopAsync();
        await using var owner = fixture.CreateContext(shop);
        owner.VariantFieldMappings.Add(VariantFieldMapping.Create("Zincir Uzunluğu", LineField.Size));
        owner.VariantFieldMappings.Add(VariantFieldMapping.Create("Tasarım Şablonu", LineField.DesignTemplate));
        await owner.SaveChangesAsync();
        return shop;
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

    /// <summary>The sync runs with no session: a context that answers for no shop, as the job's does.</summary>
    private ApplicationDbContext JobContext() => fixture.CreateContext(FakeCurrentUser.SuperAdmin());

    /// <summary>
    /// A re-read the owner asks for while a turn is reading — a variant type filed anew — outlives that turn: the turn
    /// does not put its own checkpoint over it, so the next turn reads every order since the import date again.
    /// </summary>
    [RequiresDockerFact]
    public async Task AReReadAskedForDuringATurn_IsNotOverwrittenByIt()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        store.WhileReading = async () =>
        {
            await using var owner = fixture.CreateContext(shop);
            (await owner.OrderTrackingSettings.SingleAsync()).RereadOrders();
            await owner.SaveChangesAsync();
        };
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        Assert.Null((await read.OrderTrackingSettings.SingleAsync()).OrdersCheckedUntil);
    }

    /// <summary>
    /// The same during a turn that began with no checkpoint — the first, or one a re-read started: the request writes
    /// null over null, and the turn still leaves the checkpoint unset.
    /// </summary>
    [RequiresDockerFact]
    public async Task AReReadAskedForDuringATurnWithNoCheckpoint_IsNotOverwrittenByIt()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));
        store.WhileReading = async () =>
        {
            await using var owner = fixture.CreateContext(shop);
            (await owner.OrderTrackingSettings.SingleAsync()).RereadOrders();
            await owner.SaveChangesAsync();
        };

        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        Assert.Null((await read.OrderTrackingSettings.SingleAsync()).OrdersCheckedUntil);
    }

    /// <summary>
    /// A store whose app was removed from ikas: the turn stops the sync for the shop, the schedule leaves the shop out,
    /// and nothing asks ikas again until the store is connected anew — then the schedule takes it back.
    /// </summary>
    [RequiresDockerFact]
    public async Task AConnectionIkasRefuses_StopsTheSync_UntilTheStoreIsConnectedAgain()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store { Refusal = MarketplaceErrors.CredentialsRejected };
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using (var read = fixture.CreateContext(shop))
            Assert.Equal(Now, (await read.OrderTrackingSettings.SingleAsync()).ConnectionRefusedAt);

        store.Calls = 0;
        await using (var db = JobContext())
        {
            var sync = Sync(db, store, new Bus());
            Assert.DoesNotContain(shop.TenantId.Value, await sync.ShopsAsync(CancellationToken.None));
            await sync.RunAsync(shop.TenantId.Value, CancellationToken.None);
        }
        Assert.Equal(0, store.Calls);

        await using (var owner = fixture.CreateContext(shop))
        {
            (await owner.OrderTrackingSettings.SingleAsync()).ConnectionRestored();
            await owner.SaveChangesAsync();
        }
        await using (var db = JobContext())
            Assert.Contains(shop.TenantId.Value, await Sync(db, store, new Bus()).ShopsAsync(CancellationToken.None));
    }

    /// <summary>ikas not answering is not a refusal: the next turn simply tries again.</summary>
    [RequiresDockerFact]
    public async Task IkasNotAnswering_LeavesTheSyncOn()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        store.Refusal = MarketplaceErrors.Unavailable;
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using (var read = fixture.CreateContext(shop))
            Assert.Null((await read.OrderTrackingSettings.SingleAsync()).ConnectionRefusedAt);
        await using (var db = JobContext())
            Assert.Contains(shop.TenantId.Value, await Sync(db, store, new Bus()).ShopsAsync(CancellationToken.None));
    }

    /// <summary>
    /// An order for a product added in ikas since the last catalogue read, while the product list does not answer: the
    /// turn takes nothing in — the piece would keep no link to its product — and the next turn takes it, linked.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnOrderForANewProduct_WaitsForTheCatalogue()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        var order = WebOrder("a", Now.AddDays(-1));
        store.Orders.Add(order with { Lines = [order.Lines[0] with { ProductId = "p-2" }] });
        store.Products.Add(store.Products[0] with { Id = "p-2", Name = "Bileklik" });
        store.ProductsFailure = MarketplaceErrors.Unavailable;
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using (var read = fixture.CreateContext(shop))
            Assert.False(await read.TrackedOrders.AnyAsync());

        store.ProductsFailure = null;
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using var after = fixture.CreateContext(shop);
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
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));

        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        Assert.Equal(Now, (await read.OrderTrackingSettings.SingleAsync()).OrdersCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task TheFirstTurn_TakesTheCatalogue_AndTheOrdersSinceTheImportDate_InOrder()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        var bus = new Bus();
        store.Orders.Add(WebOrder("b", Now.AddDays(-1)));
        store.Orders.Add(WebOrder("a", Now.AddDays(-2)));
        store.Orders.Add(WebOrder("old", Now.AddDays(-45)));

        await using (var db = JobContext())
            await Sync(db, store, bus).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        var orders = await read.TrackedOrders.Include(o => o.Lines).OrderBy(o => o.Number).ToListAsync();
        Assert.Equal(["a", "b"], orders.Select(o => o.ExternalOrderId));
        Assert.Equal([1, 2], orders.Select(o => o.Number));
        Assert.Equal(2, bus.Published.Count);

        var line = orders[0].Lines.Single();
        Assert.Equal("60 cm", line.Size);
        Assert.Equal("N K C 6 numara kalp", line.Personalization);
        Assert.NotNull(line.CatalogProductId);

        // The catalogue came first and left the owner's filing as it was.
        var mappings = await read.VariantFieldMappings.ToDictionaryAsync(m => m.VariantTypeName, m => m.Field);
        Assert.Equal(LineField.Size, mappings["Zincir Uzunluğu"]);
        Assert.Equal(LineField.DesignTemplate, mappings["Tasarım Şablonu"]);
        Assert.Equal("1 Numaralı", line.DesignTemplate);
    }

    /// <summary>
    /// A variant type nobody has filed fills no column, whatever its name says: "Zincir Uzunluğu" reads like a size, but
    /// the system does not guess for the shop. Its value is kept on the line as an extra until the owner files the type.
    /// </summary>
    [RequiresDockerFact]
    public async Task AVariantTypeNobodyFiled_FillsNoColumn_AndItsValueIsKeptOnTheLine()
    {
        var shop = await ConnectedShopAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));

        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        var mappings = await read.VariantFieldMappings.ToListAsync();
        Assert.All(mappings, m => Assert.Equal(LineField.Ignored, m.Field));
        Assert.Equal(
            ["Tasarım Şablonu", "Zincir Uzunluğu"],
            mappings.Select(m => m.VariantTypeName).OrderBy(n => n, StringComparer.Ordinal)
        );

        var line = (await read.TrackedOrders.Include(o => o.Lines).SingleAsync()).Lines.Single();
        Assert.Null(line.Size);
        Assert.Null(line.DesignTemplate);
        Assert.Contains(line.ExtraOptions, o => o.Name == "Zincir Uzunluğu" && o.Value == "60 cm");
    }

    /// <summary>
    /// A live store held "STİL" and "Stil" as two variant types; the database's case-insensitive collation took them for
    /// one name and refused the whole turn. They are two types to ikas, so they are two mappings here.
    /// </summary>
    [RequiresDockerFact]
    public async Task VariantTypes_ThatDifferOnlyInCase_AreTwoMappings()
    {
        var shop = await ConnectedShopAsync();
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

        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        var names = await read.VariantFieldMappings.Select(m => m.VariantTypeName).ToListAsync();
        Assert.Contains("Stil", names);
        Assert.Contains("stil", names);
        Assert.Contains("STİL", names);
        Assert.True(await read.OrderCatalogProducts.AnyAsync(p => p.ExternalProductId == "p-2"));
    }

    [RequiresDockerFact]
    public async Task TheNextTurn_TakesIkassChanges_AndKeepsTheShopsStage()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        var bus = new Bus();
        store.Orders.Add(WebOrder("a", Now.AddDays(-2)));
        await using (var db = JobContext())
            await Sync(db, store, bus).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        int orderId,
            lineId,
            stageId;
        await using (var db = fixture.CreateContext(shop))
        {
            var stage = ProductionStage.Create("P18", 1, false, true);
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
        await using (var db = JobContext())
            await Sync(db, store, bus).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        var updated = await read.TrackedOrders.Include(o => o.Lines).SingleAsync();
        Assert.Equal(TrackedOrderStatus.Shipped, updated.Status);
        Assert.Equal("815962074690", updated.TrackingNumber);
        var line = updated.Lines.Single();
        Assert.Equal(lineId, line.Id);
        Assert.Equal("70 cm", line.Size);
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
        var shop = await ConnectedShopAsync();
        var store = new Store();
        var order = WebOrder("a", Now.AddDays(-2));
        var line = order.Lines[0] with
        {
            VariantValues = [.. order.Lines[0].VariantValues, new IkasVariantValue("Hediye paketi", "Kutulu")],
        };
        store.Orders.Add(order with { Lines = [line] });

        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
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
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-2), updatedAt: Now.AddDays(-2)));
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using (var owner = fixture.CreateContext(shop))
        {
            (await owner.VariantFieldMappings.SingleAsync(m => m.VariantTypeName == "Zincir Uzunluğu")).MapTo(
                LineField.Figure
            );
            (await owner.OrderTrackingSettings.SingleAsync()).RereadOrders();
            await owner.SaveChangesAsync();
        }
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        var order = await read.TrackedOrders.Include(o => o.Lines).Include(o => o.Events).SingleAsync();
        Assert.Equal(("60 cm", null), (order.Lines.Single().Figure, order.Lines.Single().Size));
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
        var shop = await ConnectedShopAsync();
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

        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        var steps = await read.TrackedOrders.SelectMany(o => o.Events).ToListAsync();
        Assert.Equal([TrackedOrderEventKind.Created], steps.Select(e => e.Kind));
    }

    /// <summary>A typed order and a web order share one sequence: the shop's numbers never collide.</summary>
    [RequiresDockerFact]
    public async Task ATypedOrder_TakesTheNextNumberAfterTheWebOnes()
    {
        var shop = await ConnectedShopAsync();
        var store = new Store();
        var bus = new Bus();
        store.Orders.Add(WebOrder("a", Now.AddDays(-2)));
        await using (var db = JobContext())
            await Sync(db, store, bus).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var write = fixture.CreateContext(shop);
        var product = await write.OrderCatalogProducts.SingleAsync();
        var created = await new CreateTrackedOrderCommandHandler(
            write,
            shop,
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
                        null,
                        null,
                        "50 cm",
                        null,
                        null,
                        null,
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

    /// <summary>A chain length the product is not sold in cannot be typed: the form is told which ones it is.</summary>
    [RequiresDockerFact]
    public async Task AValueTheProductIsNotSoldIn_IsRefused_OnItsField()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var write = fixture.CreateContext(shop);
        var product = await write.OrderCatalogProducts.SingleAsync();
        var created = await new CreateTrackedOrderCommandHandler(
            write,
            shop,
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
                        null,
                        null,
                        "45 cm",
                        null,
                        null,
                        null,
                        false
                    ),
                ],
            },
            CancellationToken.None
        );

        Assert.True(created.IsFailure);
        Assert.Contains("Lines[0].Size", created.Error.ValidationErrors!.Keys);
        Assert.Empty(await write.TrackedOrders.ToListAsync());
    }

    /// <summary>
    /// The web shop stops selling the 50 cm chain after the order was taken: the order can still be changed — its
    /// address fixed — with the piece as the customer ordered it, but no piece can be moved onto the retired length.
    /// </summary>
    [RequiresDockerFact]
    public async Task AValueNoLongerSold_StaysOnTheLineThatHadIt_ButIsNotPickedAnew()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        int orderId;
        await using (var write = fixture.CreateContext(shop))
        {
            var product = await write.OrderCatalogProducts.SingleAsync();
            var created = await new CreateTrackedOrderCommandHandler(
                write,
                shop,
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
        await using (var owner = fixture.CreateContext(shop))
        {
            (await owner.OrderTrackingSettings.SingleAsync()).AskForCatalog();
            await owner.SaveChangesAsync();
        }
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using var edit = fixture.CreateContext(shop);
        var line = (await edit.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId)).Lines.Single();
        var handler = new UpdateTrackedOrderCommandHandler(edit, new FakeLocalizer(), new FixedTimeProvider(Now));

        var kept = await handler.Handle(
            Changed(orderId, Typed(line.CatalogProductId!.Value, line.Id, "50 cm")),
            default
        );
        var moved = await handler.Handle(Changed(orderId, Typed(line.CatalogProductId.Value, null, "50 cm")), default);

        Assert.True(kept.IsSuccess);
        Assert.True(moved.IsFailure);
        Assert.Contains("Lines[0].Size", moved.Error.ValidationErrors!.Keys);
    }

    /// <summary>
    /// The web shop renames the product after a typed order was taken: fixing the order's address keeps the piece as it
    /// was taken, and the history names only the address.
    /// </summary>
    [RequiresDockerFact]
    public async Task AProductRenamedSince_LeavesAnEditedTypedOrderAsItWasTaken()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        int orderId;
        await using (var write = fixture.CreateContext(shop))
        {
            var product = await write.OrderCatalogProducts.SingleAsync();
            var created = await new CreateTrackedOrderCommandHandler(
                write,
                shop,
                new Bus(),
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(Typed(product.Id, null, "50 cm"), CancellationToken.None);
            orderId = created.Value;
        }

        store.Products[0] = store.Products[0] with { Name = "Aile Kolyesi Yeni", MainImageId = "img-2" };
        await using (var owner = fixture.CreateContext(shop))
        {
            (await owner.OrderTrackingSettings.SingleAsync()).AskForCatalog();
            await owner.SaveChangesAsync();
        }
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using (var edit = fixture.CreateContext(shop))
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

        await using var read = fixture.CreateContext(shop);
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

    private static CreateTrackedOrderCommand Typed(int productId, int? lineId, string size) =>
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
                    null,
                    null,
                    size,
                    null,
                    null,
                    null,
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

    /// <summary>A blank box is no choice: a piece with no plating chosen is not refused for it.</summary>
    [RequiresDockerFact]
    public async Task ABlankChoice_IsNoChoice()
    {
        var shop = await ConnectedShopAsync();
        await using (var db = JobContext())
            await Sync(db, new Store(), new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var write = fixture.CreateContext(shop);
        var product = await write.OrderCatalogProducts.SingleAsync();
        var created = await new CreateTrackedOrderCommandHandler(
            write,
            shop,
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
                Lines = [new TrackedOrderLineRequest(null, product.Id, 1, 1859m, "A B", "", "", "", "", "", "", false)],
            },
            CancellationToken.None
        );

        Assert.True(created.IsSuccess);
    }

    /// <summary>The catalogue is searched word by word: "aile 3" finds "Aile Kolyesi ( 3 harfli )".</summary>
    [RequiresDockerFact]
    public async Task TheCatalogue_IsSearchedWordByWord()
    {
        var shop = await ConnectedShopAsync();
        await using (var db = JobContext())
            await Sync(db, new Store(), new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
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

    [RequiresDockerFact]
    public async Task OneShopsOrders_AreNeverAnothers()
    {
        var shop = await ConnectedShopAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        var other = FakeCurrentUser.AShop();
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
        var shop = await ConnectedShopAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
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
    public async Task AShopWithoutThePanel_IsNotSynced()
    {
        var shop = await ConnectedShopAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("a", Now.AddDays(-1)));

        await using (var db = JobContext())
            await Sync(db, store, new Bus(), TenantModules.Marketplace)
                .RunAsync(shop.TenantId!.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        Assert.Empty(await read.TrackedOrders.ToListAsync());
    }

    /// <summary>
    /// A turn re-reads every order ikas lists, changed or not: one it did not change says nothing to the shop's open
    /// pages, and one that brings a change — a tracking number — says that order changed.
    /// </summary>
    [RequiresDockerFact]
    public async Task ATurn_SaysOnlyTheOrdersIkasChanged()
    {
        var shop = await ShopWithFiledTypesAsync();
        var store = new Store();
        store.Orders.Add(WebOrder("1", Now.AddHours(-2)));
        store.Orders.Add(WebOrder("2", Now.AddHours(-1)));
        await using (var db = JobContext())
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId!.Value, CancellationToken.None);

        var changes = new OrderChangesTests.Bus();
        await using (var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin(), new OrderChangeInterceptor(changes)))
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);
        Assert.Empty(changes.Published);

        store.Orders[0] = WebOrder("1", Now.AddHours(-2), tracking: "TR123", updatedAt: Now);
        await using (var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin(), new OrderChangeInterceptor(changes)))
            await Sync(db, store, new Bus()).RunAsync(shop.TenantId.Value, CancellationToken.None);

        await using var read = fixture.CreateContext(shop);
        var shipped = await read.TrackedOrders.SingleAsync(o => o.ExternalOrderNumber == "101");
        var published = Assert.Single(changes.Published);
        Assert.Equal(shop.TenantId, published.TenantId);
        Assert.Equal([shipped.Id], published.Change.OrderIds);
    }
}
