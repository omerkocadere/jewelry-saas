using System.Linq.Expressions;
using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.DeleteTrackedOrder;
using KuyumSmart.Application.OrderTracking.Setup.SetOrderChoices;
using KuyumSmart.Application.OrderTracking.Setup.SetVariantMapping;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Infrastructure.Services;
using KuyumSmart.Infrastructure.Services.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "An order on the panel changed", said to the tenant's open pages by the save itself (<see cref="OrderChangeInterceptor"/>):
/// whatever command or job changed an order or one of its pieces, calls or history steps — and only when something did.
/// A new order is not a change: it rings as an arrival. Each change also says whether it may have changed the possible
/// duplicates, the only changes the "Mükerrerler" count is read again for.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderChangesTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 9, 0, 0, TimeSpan.Zero);

    private static readonly OrderCustomer Ayse = new(
        "Ayşe Yılmaz",
        "+905320001122",
        "İstanbul",
        "Avcılar",
        "Merkez mah."
    );

    internal sealed class Bus : IOrderChangeBus
    {
        public List<(int TenantId, OrdersChanged Change)> Published { get; } = [];

        public ChannelReader<OrdersChanged> Subscribe(int tenantId) => throw new NotSupportedException();

        public void Unsubscribe(int tenantId, ChannelReader<OrdersChanged> reader) => throw new NotSupportedException();

        public void Publish(int tenantId, OrdersChanged change) => Published.Add((tenantId, change));
    }

    private sealed class NoSync : IOrderTrackingSyncScheduler
    {
        public void RunNow(int tenantId) { }
    }

    private static OrderLineDraft Piece(string product, LineAttributes? attributes = null) =>
        new(null, null, product, null, 1, 1000m, attributes ?? new LineAttributes("A"));

    private static TrackedOrder Typed(int number, LineAttributes? attributes = null) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddDays(-1),
                Ayse,
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CashOnDelivery,
                0m,
                null,
                [Piece("Kazımalı Kolye", attributes)],
                1,
                Now.AddDays(-1)
            )
            .Value;

    private async Task<int> SeededAsync(FakeCurrentUser tenant, TrackedOrder? order = null)
    {
        await using var db = fixture.CreateContext(tenant);
        order ??= Typed(1);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    /// <summary>
    /// The panel's form saved on a <see cref="Typed"/> order: its customer, day and pieces as they are now unless one is
    /// given, each piece by its own id — so one edit after another changes only what each gives.
    /// </summary>
    private static void Edit(
        TrackedOrder order,
        OrderCustomer? customer = null,
        DateTimeOffset? orderedAt = null,
        IReadOnlyList<(int? Id, OrderLineDraft Draft)>? pieces = null
    )
    {
        pieces ??=
        [
            .. order.Lines.Select(l =>
                ((int?)l.Id, Piece(l.ProductName, new LineAttributes(l.Personalization, l.ChoicesInOrder())))
            ),
        ];
        var edited = order.Edit(
            customer ?? order.Recipient(),
            new OrderTerms(null, false, null, null),
            OrderPaymentMethod.CashOnDelivery,
            0m,
            null,
            [.. pieces.Select(p => p.Draft)],
            [.. pieces.Select(p => p.Id)],
            Now,
            paymentStatus: null,
            orderedAt,
            total: null,
            markUpdated: false
        );
        Assert.True(edited.IsSuccess);
    }

    /// <summary>What one save of <paramref name="change"/> on the order said to its tenant's open pages: that order.</summary>
    private Task<OrdersChanged> SavedAsync(FakeCurrentUser tenant, int id, Action<TrackedOrder> change) =>
        SavedAsync(tenant, id, (order, _) => change(order));

    private async Task<OrdersChanged> SavedAsync(
        FakeCurrentUser tenant,
        int id,
        Action<TrackedOrder, ApplicationDbContext> change
    )
    {
        var bus = new Bus();
        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            change(await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id), db);
            await db.SaveChangesAsync();
        }

        var (tenantId, said) = Assert.Single(bus.Published);
        Assert.Equal(tenant.TenantId, tenantId);
        Assert.Equal([id], said.OrderIds);
        return said;
    }

    // "Bu mükerrer değil": the order leaves the pairs it was in.
    [RequiresDockerFact]
    public async Task A_dismissal_publishes_a_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);

        var said = await SavedAsync(tenant, id, order => order.DismissDuplicate(true, Now));

        Assert.True(said.DuplicatesMayChange);
    }

    // A cancelled order counts for no one.
    [RequiresDockerFact]
    public async Task A_cancel_publishes_a_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);
        var reason = await fixture.CancelReasonAsync(tenant);

        var said = await SavedAsync(tenant, id, order => Assert.True(order.Cancel(Now, reason).IsSuccess));

        Assert.True(said.DuplicatesMayChange);
    }

    // A cancel taken back: the order counts again.
    [RequiresDockerFact]
    public async Task A_reopen_publishes_a_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant, Cancelled(Typed(1), await fixture.CancelReasonAsync(tenant)));

        var said = await SavedAsync(tenant, id, order => Assert.True(order.Reopen(Now).IsSuccess));

        Assert.True(said.DuplicatesMayChange);
    }

    // Whether an order counts is the rule's own question (TrackedOrder.InDuplicateRule), not whether its status moved:
    // a parcel that leaves and arrives is the same sale, and only one that comes back leaves the rule.
    [RequiresDockerFact]
    public async Task A_parcel_changes_duplicates_only_when_it_comes_back()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);

        var steps = new (string What, OrderShipment Parcel, bool MayChange)[]
        {
            ("shipped", new("DHL", "TR1", null, Now, null), false),
            ("delivered", new("DHL", "TR1", null, Now, Now.AddDays(1)), false),
            ("returned", new("DHL", "TR1", null, Now, Now.AddDays(1), Now.AddDays(5)), true),
        };

        foreach (var (what, parcel, mayChange) in steps)
        {
            var said = await SavedAsync(tenant, id, order => Assert.True(order.RecordShipment(parcel, Now).IsSuccess));
            Assert.True(mayChange == said.DuplicatesMayChange, what);
        }
    }

    // The customer set right on an order that counts for no one pairs it with no one, before or after.
    [RequiresDockerFact]
    public async Task A_customer_set_right_on_a_cancelled_order_publishes_no_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant, Cancelled(Typed(1), await fixture.CancelReasonAsync(tenant)));

        var said = await SavedAsync(
            tenant,
            id,
            order => Assert.True(order.CorrectCustomer("Ayşe Yılmaz", "+905320009999", Now).IsSuccess)
        );

        Assert.False(said.DuplicatesMayChange);
    }

    // "Siparişi sil" takes the order with its pieces. Said the same whether the pieces were read with it or the database
    // takes them: a piece taken off is a change, so a deleted order is one too.
    [RequiresDockerFact]
    public async Task A_deletion_publishes_a_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant, Cancelled(Typed(1), await fixture.CancelReasonAsync(tenant)));
        var bus = new Bus();

        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
            Assert.True(
                (
                    await new DeleteTrackedOrderCommandHandler(
                        db,
                        new FixedTimeProvider(Now),
                        new SqlDhlWriteLock(db)
                    ).Handle(new DeleteTrackedOrderCommand(id), CancellationToken.None)
                ).IsSuccess
            );

        var (_, said) = Assert.Single(bus.Published);
        Assert.Equal([id], said.OrderIds);
        Assert.True(said.DuplicatesMayChange);
    }

    private static TrackedOrder Cancelled(TrackedOrder order, OrderCancelReason reason)
    {
        Assert.True(order.Cancel(Now, reason).IsSuccess);
        return order;
    }

    // The window is part of the rule: moved, every order's duplicates may have changed, and the change names none. The
    // first save of a tenant's choices makes its settings row, which moves the window only if it leaves the default.
    [RequiresDockerFact]
    public async Task A_window_change_publishes_a_duplicate_change_naming_no_order()
    {
        var tenant = FakeCurrentUser.ATenant();

        var first = await ChoicesSavedAsync(tenant, OrderTrackingSettings.DefaultDuplicateWindowDays + 4);
        var back = await ChoicesSavedAsync(tenant, OrderTrackingSettings.DefaultDuplicateWindowDays);

        foreach (var said in new[] { first, back })
        {
            var (tenantId, change) = Assert.Single(said);
            Assert.Equal(tenant.TenantId, tenantId);
            Assert.Empty(change.OrderIds);
            Assert.True(change.DuplicatesMayChange);
        }
    }

    [RequiresDockerFact]
    public async Task A_save_of_the_choices_that_keeps_the_window_publishes_nothing()
    {
        var tenant = FakeCurrentUser.ATenant();

        var first = await ChoicesSavedAsync(tenant, OrderTrackingSettings.DefaultDuplicateWindowDays, "Altın");
        var again = await ChoicesSavedAsync(tenant, OrderTrackingSettings.DefaultDuplicateWindowDays, "Gümüş");

        Assert.Empty(first);
        Assert.Empty(again);
    }

    /// <summary>The owner saves the order choices, as the settings screen does: what the save said to the open pages.</summary>
    private async Task<List<(int TenantId, OrdersChanged Change)>> ChoicesSavedAsync(
        FakeCurrentUser tenant,
        int windowDays,
        string plating = "Altın"
    )
    {
        var bus = new Bus();
        await using var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus));
        var saved = await new SetOrderChoicesCommandHandler(db, new FixedTimeProvider(Now)).Handle(
            new SetOrderChoicesCommand
            {
                PlatingChoices = [plating],
                DuplicateWindowDays = windowDays,
            },
            CancellationToken.None
        );
        Assert.True(saved.IsSuccess);
        return bus.Published;
    }

    // The customer (their key), the day and the pieces' products are what the rule pairs orders by; each edit alone is
    // enough. A piece renamed, added or taken off changes the products the order shares.
    [RequiresDockerFact]
    public async Task An_edit_of_customer_date_or_pieces_publishes_a_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);
        int first = 0;

        var saves = new (string What, Action<TrackedOrder> Change)[]
        {
            ("customer", order => Edit(order, customer: Ayse with { Phone = "+905320009999" })),
            ("date", order => Edit(order, orderedAt: Now.AddDays(-3))),
            (
                "piece renamed",
                order =>
                {
                    first = order.Lines.Single().Id;
                    Edit(order, pieces: [(first, Piece("Kazımalı Kolye (Altın)"))]);
                }
            ),
            (
                "piece added",
                order => Edit(order, pieces: [(first, Piece("Kazımalı Kolye (Altın)")), (null, Piece("Taşlı Yüzük"))])
            ),
            ("piece taken off", order => Edit(order, pieces: [(first, Piece("Kazımalı Kolye (Altın)"))])),
        };

        foreach (var (what, change) in saves)
        {
            var said = await SavedAsync(tenant, id, change);
            Assert.True(said.DuplicatesMayChange, what);
        }
    }

    // A call is the counter's most frequent order action ("Aranacaklar"): a row of its own and a history step, and the
    // call-back day on the order — nothing the duplicate rule reads.
    [RequiresDockerFact]
    public async Task A_call_publishes_no_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);

        var said = await SavedAsync(
            tenant,
            id,
            order =>
                Assert.True(
                    order.RecordCall("Ulaşılamadı", CallBackChoice.Set, DateOnly.FromDateTime(Now.Date), Now).IsSuccess
                )
        );

        Assert.False(said.DuplicatesMayChange);
    }

    // The tenant's note on the order, and its urgency with it: the order's own columns, none of them the rule's.
    [RequiresDockerFact]
    public async Task A_note_publishes_no_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);

        var said = await SavedAsync(
            tenant,
            id,
            order =>
                Assert.True(order.EditTerms(new OrderTerms(null, true, "Kutuya kart koy", null), null, Now).IsSuccess)
        );

        Assert.False(said.DuplicatesMayChange);
    }

    /// <summary>
    /// The interceptor reads the change tracker once a save, whatever the save holds — orders, pieces, their choices, a
    /// call, the settings: every save of every module pays for it, the ones with no order too.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_save_costs_one_change_scan_for_its_order_changes()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant, Typed(1, new LineAttributes("A", [new(LineField.Size, "Boy", "17 cm")])));
        var size = 17;

        // The same save each time: a piece's size typed anew, a call, the settings asked to read the orders again.
        async Task<int> ScansAsync(params Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[] interceptors)
        {
            await using var db = fixture.CreateContext(tenant, interceptors);
            var order = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
            Edit(
                order,
                pieces:
                [
                    (
                        order.Lines.Single().Id,
                        Piece("Kazımalı Kolye", new LineAttributes("A", [new(LineField.Size, "Boy", $"{++size} cm")]))
                    ),
                ]
            );
            Assert.True(order.RecordCall("Ulaşılamadı", CallBackChoice.Keep, null, Now).IsSuccess);
            (await db.OrderTrackingSettings.SingleOrDefaultAsync())?.RereadOrders();
            var scans = 0;
            db.ChangeTracker.DetectingAllChanges += (_, _) => scans++;
            await db.SaveChangesAsync();
            return scans;
        }

        var without = await ScansAsync();
        var with = await ScansAsync(new OrderChangeInterceptor(new Bus()));

        Assert.Equal(without + 1, with);
    }

    // A piece moved to a stage changes the piece's row and a history step, not the order's own row — nor anything the
    // duplicate rule reads.
    [RequiresDockerFact]
    public async Task A_stage_change_publishes_no_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);
        int stageId;
        await using (var seed = fixture.CreateContext(tenant))
        {
            var stage = ProductionStage.Create("Döküm", 1, color: StageColor.Orange, isActive: true);
            seed.ProductionStages.Add(stage);
            await seed.SaveChangesAsync();
            stageId = stage.Id;
        }

        var said = await SavedAsync(
            tenant,
            id,
            order => Assert.True(order.SetLineStage(order.Lines.Single().Id, stageId, "Döküm", Now).IsSuccess)
        );

        Assert.False(said.DuplicatesMayChange);
    }

    /// <summary>
    /// A piece's choices are not what the rule pairs orders by. The owner filed a variant type anew and the sync read the
    /// same version again: only the piece's choices change — no row of the piece's own, no history step — and the open
    /// pages still hear of it. The size typed again in the panel's form: the piece is applied anew, its product name
    /// written back as it was.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_piece_choice_change_publishes_no_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var web = await SeededAsync(tenant, TrackedOrder.Import(1, Web(lengthFiledAs: LineField.Ignored), Now));
        var typed = await SeededAsync(tenant, Typed(2, new LineAttributes("A", [new(LineField.Size, "Boy", "17 cm")])));

        var refiled = await SavedAsync(
            tenant,
            web,
            (order, db) =>
            {
                Assert.True(order.ApplyChannel(Web(lengthFiledAs: LineField.Size), Now));
                Assert.Equal(EntityState.Unchanged, db.Entry(order.Lines.Single()).State);
            }
        );
        var resized = await SavedAsync(
            tenant,
            typed,
            order =>
                Edit(
                    order,
                    pieces:
                    [
                        (
                            order.Lines.Single().Id,
                            Piece("Kazımalı Kolye", new LineAttributes("A", [new(LineField.Size, "Boy", "18 cm")]))
                        ),
                    ]
                )
        );

        Assert.False(refiled.DuplicatesMayChange);
        Assert.False(resized.DuplicatesMayChange);
    }

    private static ChannelOrder Web(LineField lengthFiledAs) =>
        new(
            "ikas-1",
            "4410",
            Now.AddDays(-1),
            Ayse,
            [
                new OrderLineDraft(
                    null,
                    "p-1",
                    "Aile Kolyesi",
                    null,
                    1,
                    1000m,
                    new LineAttributes("A", [new(lengthFiledAs, "Zincir Uzunluğu", "60 cm")]),
                    ExternalLineId: "l-1"
                ),
            ],
            0m,
            1000m,
            OrderPaymentMethod.CreditCard,
            null,
            null,
            1,
            TrackedOrderStatus.Open,
            new OrderShipment(null, null, null, null, null),
            null,
            Now.AddDays(-1)
        );

    // The mapping move goes past the change tracker and says itself which orders' choices moved column: a column of a
    // choice, which the rule never reads.
    [RequiresDockerFact]
    public async Task A_mapping_move_publishes_no_duplicate_change()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(
            tenant,
            Typed(1, new LineAttributes("A", [new(LineField.Ignored, "Bilezik Ölçüsü", "17 cm")]))
        );
        int mappingId;
        await using (var seed = fixture.CreateContext(tenant))
        {
            var mapping = VariantFieldMapping.Create("Bilezik Ölçüsü", LineField.Ignored);
            seed.VariantFieldMappings.Add(mapping);
            await seed.SaveChangesAsync();
            mappingId = mapping.Id;
        }
        var bus = new Bus();

        // The interceptor attached as in production: the command's own save (the mapping, the settings' re-read) adds no
        // second change.
        await using (var owner = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            var filed = await new SetVariantMappingCommandHandler(
                owner,
                tenant,
                new NoSync(),
                bus,
                new FixedTimeProvider(Now)
            ).Handle(new SetVariantMappingCommand(mappingId, LineField.Size), CancellationToken.None);
            Assert.True(filed.IsSuccess);
        }

        var (tenantId, said) = Assert.Single(bus.Published);
        Assert.Equal(tenant.TenantId, tenantId);
        Assert.Equal([id], said.OrderIds);
        Assert.False(said.DuplicatesMayChange);
    }

    /// <summary>
    /// The tab that saved hears its own change: the bus hands a tenant's change to every page the tenant has open — each
    /// connection of the notification stream subscribes on its own, the author's among them — and to no other tenant's.
    /// So the order list leaves the duplicate count to the stream (<c>OrderDuplicateAlerts</c>).
    /// </summary>
    [RequiresDockerFact]
    public async Task A_change_reaches_every_open_page_of_its_tenant_the_authors_own_included()
    {
        var tenant = FakeCurrentUser.ATenant();
        var other = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);
        var bus = new OrderChangeBus();
        var authors = bus.Subscribe(tenant.TenantId!.Value);
        var colleagues = bus.Subscribe(tenant.TenantId.Value);
        var others = bus.Subscribe(other.TenantId!.Value);

        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            var order = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
            order.DismissDuplicate(true, Now);
            await db.SaveChangesAsync();
        }

        foreach (var page in new[] { authors, colleagues })
        {
            Assert.True(page.TryRead(out var heard));
            Assert.Equal([id], heard.OrderIds);
            Assert.True(heard.DuplicatesMayChange);
            Assert.False(page.TryRead(out _));
        }
        Assert.False(others.TryRead(out _));
    }

    /// <summary>
    /// The save asks <see cref="TrackedOrder.InDuplicateRule"/> of the order as it was, which it has only as the order's
    /// own columns: a condition on a piece, a call or the customer's record would read nothing there and miss the
    /// change.
    /// </summary>
    [Fact]
    public void The_duplicate_rule_takes_an_order_in_by_its_own_columns_only()
    {
        var read = new MembersOf<TrackedOrder>();
        read.Visit(TrackedOrder.InDuplicateRule);

        Assert.NotEmpty(read.Names);
        Assert.All(
            read.Names,
            name =>
            {
                var type = typeof(TrackedOrder).GetProperty(name)!.PropertyType;
                Assert.True(type.IsValueType || type == typeof(string), name);
            }
        );
    }

    /// <summary>
    /// What the rule's rows carry of an order (<see cref="DuplicateCandidate"/>) besides its id, the number and status
    /// shown beside it and a piece's product, is what pairs it — and a column the save watches: one added to the rows and
    /// not here would leave the count stale after the change that should move it.
    /// </summary>
    [Fact]
    public void Every_column_the_duplicate_rule_pairs_by_is_watched()
    {
        string[] notPairing =
        [
            nameof(DuplicateCandidate.OrderId),
            nameof(DuplicateCandidate.Number),
            nameof(DuplicateCandidate.Status),
            nameof(DuplicateCandidate.ProductName),
        ];

        var pairing = typeof(DuplicateCandidate).GetProperties().Select(p => p.Name).Except(notPairing).Order();

        Assert.Equal(pairing, OrderChangeInterceptor.PairingColumns.Order());
    }

    private sealed class MembersOf<T> : ExpressionVisitor
    {
        public HashSet<string> Names { get; } = [];

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression?.Type == typeof(T))
                Names.Add(node.Member.Name);
            return base.VisitMember(node);
        }
    }

    // A new order rings as an arrival; said again as a change, every open page would ask for the list twice.
    [RequiresDockerFact]
    public async Task ANewOrder_IsNoChange()
    {
        var tenant = FakeCurrentUser.ATenant();
        var bus = new Bus();

        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            db.TrackedOrders.Add(Typed(1));
            await db.SaveChangesAsync();
        }

        Assert.Empty(bus.Published);
    }

    [RequiresDockerFact]
    public async Task ASaveThatChangesNothing_SaysNothing()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);
        var bus = new Bus();

        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            var order = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
            order.DismissDuplicate(false, Now);
            await db.SaveChangesAsync();
        }

        Assert.Empty(bus.Published);
    }
}
