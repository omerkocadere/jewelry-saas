using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The list's filters against a real database: the kind, group, stock-or-drawing, product, chain, size, figure and stage
/// describe one piece, the letters are looked for on that piece, and the product's name is never searched.
/// </summary>
/// <remarks>
/// Two orders, each with a necklace and a bracelet: Emel's necklace reads "H-A-H" and her bracelet nothing; Berfin's
/// necklace reads "a" and her bracelet "M P A B H S". The necklaces differ — Emel's is a Tasma from stock, Berfin's an
/// Aile to be drawn — and the bracelet is the same product, from stock.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TrackedOrderListFilterTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 9, 0, 0, TimeSpan.Zero);

    private sealed record Seeded(
        FakeCurrentUser User,
        int Kolye,
        int Bileklik,
        int Tasma,
        int Aile,
        int TasmaKolye,
        int AileKolye,
        int Bracelet,
        int Workshop,
        int Polish
    );

    private static OrderCatalogProduct Product(string name, int kindId, int[] groupIds, CatalogFulfilment fulfilment)
    {
        var product = OrderCatalogProduct.FromChannel(name);
        product.TakeChannel(name, null, 1000m, null, true, []);
        product.Classify(kindId, groupIds, fulfilment);
        return product;
    }

    private static OrderLineDraft Piece(OrderCatalogProduct product, string? letters) =>
        new(product.Id, null, product.Name, null, 1, 1000m, new LineAttributes(Personalization: letters));

    private static TrackedOrder Order(int number, string customer, params OrderLineDraft[] lines) =>
        OrderIn(number, customer, "İstanbul", "Avcılar", lines);

    private static TrackedOrder OrderIn(
        int number,
        string customer,
        string city,
        string district,
        params OrderLineDraft[] lines
    ) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddHours(-number),
                new OrderCustomer(customer, "05321112233", city, district, "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                lines,
                1,
                Now
            )
            .Value;

    private async Task<Seeded> TenantAsync()
    {
        var user = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(user);

        var kolye = OrderProductKind.Create("Kolye", 1);
        var bileklik = OrderProductKind.Create("Bileklik", 2);
        db.OrderProductKinds.AddRange(kolye, bileklik);
        var workshop = ProductionStage.Create("Atölyede", 1, StageColor.Orange);
        var polish = ProductionStage.Create("Cilada", 2, StageColor.Blue);
        db.ProductionStages.AddRange(workshop, polish);
        await db.SaveChangesAsync();

        var tasma = OrderProductGroup.Create(kolye.Id, "Tasma", 1);
        var aile = OrderProductGroup.Create(kolye.Id, "Aile", 2);
        db.OrderProductGroups.AddRange(tasma, aile);
        await db.SaveChangesAsync();

        // Every name holds "Altın Kaplama", as the web shop's do: a search for it must find no order.
        var tasmaKolye = Product(
            "Harfli Tasma Kolye - 14 Ayar Altın Kaplama",
            kolye.Id,
            [tasma.Id],
            CatalogFulfilment.Stock
        );
        var aileKolye = Product("Aile Kolyesi - 14 Ayar Altın Kaplama", kolye.Id, [aile.Id], CatalogFulfilment.Drawing);
        var bracelet = Product("Harfli Bileklik - 14 Ayar Altın Kaplama", bileklik.Id, [], CatalogFulfilment.Stock);
        db.OrderCatalogProducts.AddRange(tasmaKolye, aileKolye, bracelet);
        await db.SaveChangesAsync();

        db.TrackedOrders.AddRange(
            Order(1, "Emel Acemi", Piece(tasmaKolye, "H-A-H"), Piece(bracelet, null)),
            Order(2, "Berfin Ay", Piece(aileKolye, "a"), Piece(bracelet, "M P A B H S"))
        );
        await db.SaveChangesAsync();

        return new Seeded(
            user,
            kolye.Id,
            bileklik.Id,
            tasma.Id,
            aile.Id,
            tasmaKolye.Id,
            aileKolye.Id,
            bracelet.Id,
            workshop.Id,
            polish.Id
        );
    }

    private async Task<IReadOnlyList<TrackedOrderListItemDto>> ListAsync(Seeded tenant, GetTrackedOrdersQuery query)
    {
        await using var read = fixture.CreateContext(tenant.User);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            query,
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return [.. page.Value.Items];
    }

    /// <summary>The numbers of the orders found, in order: "1,2" — "" for none.</summary>
    private async Task<string> NumbersAsync(Seeded tenant, GetTrackedOrdersQuery query) =>
        string.Join(',', (await ListAsync(tenant, query)).Select(o => o.Number).Order());

    /// <summary>
    /// A row is a piece: the order still lists every piece, and the ones the filter chose are marked, so the tenant
    /// sees what brought the order and what else is on it.
    /// </summary>
    [RequiresDockerFact]
    public async Task AMatchedPiece_IsMarked_AndTheOthersAreStillListed()
    {
        var tenant = await TenantAsync();

        var emel = (await ListAsync(tenant, new GetTrackedOrdersQuery { ProductKindId = tenant.Bileklik })).Single(o =>
            o.Number == 1
        );
        Assert.Equal(2, emel.Lines.Count);
        Assert.True(emel.Lines.Single(l => l.ProductName.StartsWith("Harfli Bileklik")).IsMatch);
        Assert.False(emel.Lines.Single(l => l.ProductName.StartsWith("Harfli Tasma")).IsMatch);

        var unfiltered = await ListAsync(tenant, new GetTrackedOrdersQuery());
        Assert.All(unfiltered.SelectMany(o => o.Lines), l => Assert.False(l.IsMatch));
    }

    /// <summary>
    /// With no piece filter, the letters alone choose: the bracelet reading "M P A B H S" is marked and Berfin's necklace
    /// is not; an order found by its customer's name was brought by no piece.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASearchAlone_MarksOnlyThePieceHoldingTheLetters()
    {
        var tenant = await TenantAsync();

        var berfin = (await ListAsync(tenant, new GetTrackedOrdersQuery { SearchTerm = "mpabhs" })).Single();
        Assert.True(berfin.Lines.Single(l => l.ProductName.StartsWith("Harfli Bileklik")).IsMatch);
        Assert.False(berfin.Lines.Single(l => l.ProductName.StartsWith("Aile Kolyesi")).IsMatch);

        var byName = (await ListAsync(tenant, new GetTrackedOrdersQuery { SearchTerm = "Berfin" })).Single();
        Assert.All(byName.Lines, l => Assert.False(l.IsMatch));
    }

    /// <summary>
    /// A day is the tenant's: an order placed at 00:00 in Istanbul (21:00 UTC the evening before) is that morning's order,
    /// and one placed at 23:00 the evening before is not.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheOrderDay_IsTheTenantsDay()
    {
        var tenant = await TenantAsync();
        await using (var db = fixture.CreateContext(tenant.User))
        {
            var product = await db.OrderCatalogProducts.FirstAsync(p => p.Id == tenant.Bracelet);
            // Now − 12 h = 2026-10-20 21:00 UTC = 21.10 00:00 in Istanbul; Now − 13 h = 20.10 23:00 there.
            db.TrackedOrders.AddRange(
                Order(12, "Gece Yarısı", Piece(product, null)),
                Order(13, "Akşam", Piece(product, null))
            );
            await db.SaveChangesAsync();
        }

        var day = new DateOnly(2026, 10, 21);
        Assert.Equal("1,2,12", await NumbersAsync(tenant, new GetTrackedOrdersQuery { From = day, To = day }));
        Assert.Equal(
            "13",
            await NumbersAsync(tenant, new GetTrackedOrdersQuery { From = day.AddDays(-1), To = day.AddDays(-1) })
        );
    }

    /// <summary>
    /// The period reads the day the tenant chose: the order day, the day the order came into the panel, or the day of
    /// its latest step. A piece moved to a stage is a step — the order's own row is not what changed — and a recount of
    /// the customer's orders is none. The row says what the step was, and the list sorts by it.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePeriod_ReadsTheChosenDay()
    {
        var tenant = await TenantAsync();
        var staged = Now.AddDays(2);
        await using (var db = fixture.CreateContext(tenant.User))
        {
            var emel = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 1);
            Assert.True(emel.SetLinesStage([emel.Lines.First().Id], tenant.Workshop, "Atölyede", staged).IsSuccess);
            var berfin = await db.TrackedOrders.SingleAsync(o => o.Number == 2);
            berfin.CountAs(5);
            // Typed five days after it was placed.
            berfin.Created = Now.AddDays(5);
            await db.SaveChangesAsync();
        }

        var orderDay = new DateOnly(2026, 10, 21);
        var stageDay = new DateOnly(2026, 10, 23);
        var typedDay = new DateOnly(2026, 10, 26);
        Assert.Equal("1,2", await NumbersAsync(tenant, new GetTrackedOrdersQuery { From = orderDay, To = orderDay }));
        Assert.Equal("", await NumbersAsync(tenant, new GetTrackedOrdersQuery { From = stageDay, To = stageDay }));
        Assert.Equal(
            "1",
            await NumbersAsync(
                tenant,
                new GetTrackedOrdersQuery
                {
                    From = stageDay,
                    To = stageDay,
                    DateOf = OrderDate.LastActivity,
                }
            )
        );
        Assert.Equal(
            "2",
            await NumbersAsync(
                tenant,
                new GetTrackedOrdersQuery
                {
                    From = typedDay,
                    To = typedDay,
                    DateOf = OrderDate.Added,
                }
            )
        );

        var rows = await ListAsync(tenant, new GetTrackedOrdersQuery { OrderBy = "lastActivityAt desc" });
        Assert.Equal([1, 2], rows.Select(o => o.Number));
        Assert.Equal(TrackedOrderEventKind.StageChanged, rows[0].LastActivity.Kind);
        Assert.Equal(staged, rows[0].LastActivity.At);
        Assert.Equal(TrackedOrderEventKind.Created, rows[1].LastActivity.Kind);
        Assert.Equal(Now, rows[1].LastActivity.At);
        Assert.Equal(Now.AddDays(5), rows[1].Created);
    }

    /// <summary>
    /// The customer's name is a column the list sorts by, in the Turkish alphabet the database runs under: "Cemre" before
    /// "Çağla" and "Irmak" before "İlker", which a Latin collation reads the other way round.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCustomerName_SortsInTheTurkishAlphabet()
    {
        var tenant = await TenantAsync();
        await using (var db = fixture.CreateContext(tenant.User))
        {
            OrderLineDraft piece = new(tenant.Bracelet, null, "Harfli Bileklik", null, 1, 1000m, new LineAttributes());
            db.TrackedOrders.AddRange(
                Order(3, "Çağla Er", piece),
                Order(4, "Cemre Bal", piece),
                Order(5, "İlker Can", piece),
                Order(6, "Irmak Su", piece)
            );
            await db.SaveChangesAsync();
        }

        var ascending = await ListAsync(tenant, new GetTrackedOrdersQuery { OrderBy = "customerName asc" });
        Assert.Equal(
            ["Berfin Ay", "Cemre Bal", "Çağla Er", "Emel Acemi", "Irmak Su", "İlker Can"],
            ascending.Select(o => o.CustomerName)
        );

        var descending = await ListAsync(tenant, new GetTrackedOrdersQuery { OrderBy = "customerName desc" });
        Assert.Equal(ascending.Select(o => o.CustomerName).Reverse(), descending.Select(o => o.CustomerName));
    }

    /// <summary>
    /// "Kargo tarihine göre" is a day the period can read — "3 gün önce kargoya verdiklerim": either end may be left open,
    /// an order with no shipping day is in no period, and the order day is no longer what it reads. The row carries the
    /// day itself.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheShippingDay_IsADayThePeriodReads()
    {
        var tenant = await TenantAsync();
        var threeDaysAgo = new DateOnly(2026, 10, 18);
        await using (var db = fixture.CreateContext(tenant.User))
        {
            var emel = await db.TrackedOrders.SingleAsync(o => o.Number == 1);
            var parcel = new OrderShipment("DHL eCommerce", "123", null, threeDaysAgo.AtTenantMidnight(), null);
            Assert.True(emel.RecordShipment(parcel, Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        static GetTrackedOrdersQuery Shipped(DateOnly? from, DateOnly? to) =>
            new()
            {
                From = from,
                To = to,
                DateOf = OrderDate.Shipped,
            };

        // The one day itself, both its ends — the day is the tenant's midnight, so the period takes it whole.
        Assert.Equal("1", await NumbersAsync(tenant, Shipped(threeDaysAgo, threeDaysAgo)));
        // From a day on, up to a day, and neither: an order with no shipping day is in none of them.
        Assert.Equal("1", await NumbersAsync(tenant, Shipped(threeDaysAgo, null)));
        Assert.Equal("1", await NumbersAsync(tenant, Shipped(null, threeDaysAgo.AddDays(1))));
        Assert.Equal("", await NumbersAsync(tenant, Shipped(threeDaysAgo.AddDays(1), null)));
        Assert.Equal("", await NumbersAsync(tenant, Shipped(null, threeDaysAgo.AddDays(-1))));
        // Both orders were placed on the 21st and only the first has shipped, on the 18th: the period reads the day it
        // is told to — the order day finds both, the shipping day neither.
        var placed = new DateOnly(2026, 10, 21);
        Assert.Equal("1,2", await NumbersAsync(tenant, new GetTrackedOrdersQuery { From = placed, To = placed }));
        Assert.Equal("", await NumbersAsync(tenant, Shipped(placed, placed)));

        var rows = await ListAsync(tenant, new GetTrackedOrdersQuery());
        Assert.Equal(threeDaysAgo.AtTenantMidnight(), rows.Single(o => o.Number == 1).ShippedAt);
        Assert.Null(rows.Single(o => o.Number == 2).ShippedAt);
    }

    /// <summary>
    /// "Özel tarihe göre" is a day the period can read, like the ship day: a day with no time to it, both ends of the
    /// period taken, either left open, and an order with no special day is in no period. The row carries the day.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSpecialDay_IsADayThePeriodReads()
    {
        var tenant = await TenantAsync();
        var special = new DateOnly(2026, 11, 3);
        await using (var db = fixture.CreateContext(tenant.User))
        {
            var emel = await db.TrackedOrders.SingleAsync(o => o.Number == 1);
            Assert.True(emel.EditTerms(new OrderTerms(special, false, null, null), null, Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        static GetTrackedOrdersQuery Special(DateOnly? from, DateOnly? to) =>
            new()
            {
                From = from,
                To = to,
                DateOf = OrderDate.SpecialShipDate,
            };

        // The one day itself, both its ends.
        Assert.Equal("1", await NumbersAsync(tenant, Special(special, special)));
        // From a day on, up to a day, and neither: the order with no special day is in none of them.
        Assert.Equal("1", await NumbersAsync(tenant, Special(special, null)));
        Assert.Equal("1", await NumbersAsync(tenant, Special(null, special)));
        Assert.Equal("", await NumbersAsync(tenant, Special(special.AddDays(1), null)));
        Assert.Equal("", await NumbersAsync(tenant, Special(null, special.AddDays(-1))));
        // Both orders were placed on the 21st: the order day finds both, the special day neither.
        var placed = new DateOnly(2026, 10, 21);
        Assert.Equal("1,2", await NumbersAsync(tenant, new GetTrackedOrdersQuery { From = placed, To = placed }));
        Assert.Equal("", await NumbersAsync(tenant, Special(placed, placed)));

        var rows = await ListAsync(tenant, new GetTrackedOrdersQuery());
        Assert.Equal(special, rows.Single(o => o.Number == 1).SpecialShipDate);
        Assert.Null(rows.Single(o => o.Number == 2).SpecialShipDate);
    }

    /// <summary>
    /// "Güncellenenler" is an order filter: it finds the orders the tenant marked, whatever their pieces are, and the
    /// row says when.
    /// </summary>
    [RequiresDockerFact]
    public async Task UpdatedOnly_FindsMarkedOrders()
    {
        var tenant = await TenantAsync();
        await using (var db = fixture.CreateContext(tenant.User))
        {
            var emel = await db.TrackedOrders.SingleAsync(o => o.Number == 1);
            Assert.True(emel.SetMarkedUpdated(true, Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        var found = await ListAsync(tenant, new GetTrackedOrdersQuery { UpdatedOnly = true });

        Assert.Equal(1, Assert.Single(found).Number);
        Assert.Equal(Now, found[0].MarkedUpdatedAt);
        Assert.All(
            (await ListAsync(tenant, new GetTrackedOrdersQuery())).Where(o => o.Number != 1),
            o => Assert.Null(o.MarkedUpdatedAt)
        );
    }

    /// <summary>
    /// "Güncellenenler" narrows with the piece filters like any other: a marked order is found only when one of its
    /// pieces also answers them — the mark is the order's, the piece filters are the pieces'.
    /// </summary>
    [RequiresDockerFact]
    public async Task UpdatedOnly_WithAPieceFilter_FindsMarkedOrdersWithSuchAPiece()
    {
        var tenant = await TenantAsync();
        await using (var db = fixture.CreateContext(tenant.User))
        {
            var bracelet = await db.OrderCatalogProducts.SingleAsync(p => p.Id == tenant.Bracelet);
            // Emel's order (a Kolye and a Bileklik) and one of a Bileklik alone are marked; Berfin's, with the drawn
            // Kolye, is not.
            db.TrackedOrders.Add(Order(3, "Sude Kara", Piece(bracelet, null)));
            await db.SaveChangesAsync();
            foreach (var order in await db.TrackedOrders.Where(o => o.Number == 1 || o.Number == 3).ToListAsync())
                Assert.True(order.SetMarkedUpdated(true, Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        Assert.Equal("1,3", await NumbersAsync(tenant, new() { UpdatedOnly = true }));
        Assert.Equal("1", await NumbersAsync(tenant, new() { UpdatedOnly = true, ProductKindId = tenant.Kolye }));
        Assert.Equal("1,3", await NumbersAsync(tenant, new() { UpdatedOnly = true, ProductKindId = tenant.Bileklik }));
        // Berfin's order has the drawn piece but is not marked; Emel's is marked and has none.
        Assert.Equal("2", await NumbersAsync(tenant, new() { Fulfilment = CatalogFulfilment.Drawing }));
        Assert.Equal(
            "",
            await NumbersAsync(tenant, new() { UpdatedOnly = true, Fulfilment = CatalogFulfilment.Drawing })
        );
    }

    /// <summary>"Havale bekleniyor" is a transfer not yet in: the method and the state, each a filter.</summary>
    [RequiresDockerFact]
    public async Task PaymentFilters_FindAwaitedTransfers()
    {
        var tenant = await TenantAsync();
        await using (var db = fixture.CreateContext(tenant.User))
        {
            var orders = await db.TrackedOrders.OrderBy(o => o.Number).ToListAsync();
            orders[0].ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Awaiting, Now);
            orders[1].ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Received, Now);
            await db.SaveChangesAsync();
        }

        Assert.Equal(
            "1",
            await NumbersAsync(
                tenant,
                new GetTrackedOrdersQuery
                {
                    PaymentMethod = OrderPaymentMethod.BankTransfer,
                    PaymentStatus = OrderPaymentStatus.Awaiting,
                }
            )
        );
        Assert.Equal(
            "1,2",
            await NumbersAsync(tenant, new GetTrackedOrdersQuery { PaymentMethod = OrderPaymentMethod.BankTransfer })
        );
    }

    /// <summary>
    /// "Aranacaklar" lists every order holding a call-back day, whichever day — one for the 25th is found on the 21st,
    /// not first on the 25th — and its "due" form only those whose day has come (today or past, on the tenant's day).
    /// The row carries the day and how far it is: 0 today, negative once it is overdue. A call that closes the
    /// call-back takes the order off.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACallBack_IsFound_ByTheListAndByItsDueForm_UntilACallClosesIt()
    {
        var tenant = await TenantAsync();
        // Now is 21.10 tenant time: Emel's was due on the 19th, Berfin's is on the 25th.
        await RecordCallsAsync(tenant, new DateOnly(2026, 10, 19), new DateOnly(2026, 10, 25));

        Assert.Equal("1,2", await NumbersAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Planned }));
        Assert.Equal("1", await NumbersAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Due }));
        var rows = await ListAsync(tenant, new GetTrackedOrdersQuery());
        Assert.Equal(new DateOnly(2026, 10, 19), rows.Single(o => o.Number == 1).CallBackOn);
        Assert.Equal(-2, rows.Single(o => o.Number == 1).CallBackInDays);
        Assert.Equal(new DateOnly(2026, 10, 25), rows.Single(o => o.Number == 2).CallBackOn);
        Assert.Equal(4, rows.Single(o => o.Number == 2).CallBackInDays);

        await using (var db = fixture.CreateContext(tenant.User))
        {
            var orders = await db.TrackedOrders.OrderBy(o => o.Number).ToListAsync();
            // Today is due too; and Berfin's call closes hers.
            orders[0].SetCallBack(new DateOnly(2026, 10, 21), null, Now);
            Assert.True(orders[1].RecordCall("Aradım, hallettik", CallBackChoice.Done, null, Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        Assert.Equal("1", await NumbersAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Planned }));
        Assert.Equal("1", await NumbersAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Due }));
        rows = await ListAsync(tenant, new GetTrackedOrdersQuery());
        Assert.Equal(0, rows.Single(o => o.Number == 1).CallBackInDays);
        Assert.Null(rows.Single(o => o.Number == 2).CallBackOn);
        Assert.Null(rows.Single(o => o.Number == 2).CallBackInDays);
    }

    /// <summary>
    /// "Aranacaklar" is a call queue: the soonest call-back first, whenever the order was taken — until the tenant picks a
    /// column. Orders of one day keep the id's order, so a page never repeats or skips one; the list without the filter
    /// is still newest first, and the sheet runs the way the list does.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCallBackList_RunsFromTheSoonestDay_UntilAColumnIsChosen()
    {
        var tenant = await TenantAsync();
        await RecordCallsAsync(tenant, new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 21));

        // Emel's (#1, the newer order) is to be called on the 25th, Berfin's (#2) on the 21st: Berfin's leads.
        var any = new GetTrackedOrdersQuery { Call = CallFilter.Planned };
        Assert.Equal("2,1", await NumbersInOrderAsync(tenant, any));
        Assert.Equal(
            "2,1",
            await SheetOrderAsync(tenant, new ExportTrackedOrdersQuery { Call = CallFilter.Planned })
        );
        // The due form runs the same way, and a column the tenant chose wins; with the filter off the list is newest first.
        Assert.Equal(
            "2",
            await NumbersInOrderAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Due })
        );
        Assert.Equal("1,2", await NumbersInOrderAsync(tenant, any with { OrderBy = "number asc" }));
        Assert.Equal("1,2", await NumbersInOrderAsync(tenant, new GetTrackedOrdersQuery()));

        // Both on one day: the id settles it.
        await RecordCallsAsync(tenant, new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 25));
        Assert.Equal("1,2", await NumbersInOrderAsync(tenant, any));
    }

    /// <summary>
    /// "Aranmışlar" are the orders with a call on record — whatever the call said, and whether or not it left a call-back
    /// day. A call taken out leaves no mark: an order whose only call was deleted is not among them.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCalledFilter_FindsTheOrdersWithACall_AndADeletedCallLeavesNoMark()
    {
        var tenant = await TenantAsync();
        Assert.Equal("", await NumbersAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Called }));

        // #1 is called and done (no day left); #2 is called and to be called again.
        await using (var db = fixture.CreateContext(tenant.User))
        {
            var orders = await db.TrackedOrders.OrderBy(o => o.Number).ToListAsync();
            Assert.True(orders[0].RecordCall("Aradım, hallettik", CallBackChoice.Done, null, Now).IsSuccess);
            Assert.True(orders[1].RecordCall("Yarın tekrar", CallBackChoice.Set, new DateOnly(2026, 10, 25), Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        Assert.Equal("1,2", await NumbersAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Called }));
        // Only #2 still holds a day: "Aranacaklar" is a narrower question than "Aranmışlar".
        Assert.Equal("2", await NumbersAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Planned }));

        await using (var db = fixture.CreateContext(tenant.User))
        {
            var first = await db.TrackedOrders.Include(o => o.Calls).Include(o => o.Events).SingleAsync(o => o.Number == 1);
            Assert.True(first.DeleteCall(first.Calls.Single(), Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        Assert.Equal("2", await NumbersAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Called }));
    }

    /// <summary>
    /// Only "Aranacaklar" and "Günü gelmiş" run by the call-back day. "Aranmışlar" keeps the list's newest-first order —
    /// most of its orders have no day — and the sheet runs the same way.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCalledList_KeepsTheNewestFirstOrder()
    {
        var tenant = await TenantAsync();
        // #1 (the newer order) is to be called on the 25th, #2 on the 21st: by day, #2 leads; newest first, #1 does.
        await RecordCallsAsync(tenant, new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 21));

        Assert.Equal("2,1", await NumbersInOrderAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Planned }));
        Assert.Equal("1,2", await NumbersInOrderAsync(tenant, new GetTrackedOrdersQuery { Call = CallFilter.Called }));
        Assert.Equal("1,2", await SheetOrderAsync(tenant, new ExportTrackedOrdersQuery { Call = CallFilter.Called }));
        Assert.Equal("2,1", await SheetOrderAsync(tenant, new ExportTrackedOrdersQuery { Call = CallFilter.Planned }));
    }

    /// <summary>One call on each of the tenant's two orders, #1 then #2, each setting its call-back to these days.</summary>
    private async Task RecordCallsAsync(Seeded tenant, DateOnly first, DateOnly second)
    {
        await using var db = fixture.CreateContext(tenant.User);
        var orders = await db.TrackedOrders.OrderBy(o => o.Number).ToListAsync();
        Assert.True(orders[0].RecordCall("Arayacağız", CallBackChoice.Set, first, Now).IsSuccess);
        Assert.True(orders[1].RecordCall("Arayacağız", CallBackChoice.Set, second, Now).IsSuccess);
        await db.SaveChangesAsync();
    }

    /// <summary>The numbers of the orders found, as the list puts them: "2,1".</summary>
    private async Task<string> NumbersInOrderAsync(Seeded tenant, GetTrackedOrdersQuery query) =>
        string.Join(',', (await ListAsync(tenant, query)).Select(o => o.Number));

    /// <summary>The numbers of the orders the sheet holds, in the sheet's order — one per order, though it has a row a piece.</summary>
    private async Task<string> SheetOrderAsync(Seeded tenant, ExportTrackedOrdersQuery query)
    {
        var sheet = new SheetCells();
        await using var read = fixture.CreateContext(tenant.User);
        var exported = await new ExportTrackedOrdersQueryHandler(
            read,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            sheet,
            sheet
        ).Handle(query, CancellationToken.None);

        Assert.True(exported.IsSuccess);
        return string.Join(',', sheet.Rows.Select(r => Convert.ToInt32(r["Export.OrderTracking.Number"])).Distinct());
    }

    /// <summary>The list pages orders, not pieces: a page never cuts an order in two.</summary>
    [RequiresDockerFact]
    public async Task APage_HoldsWholeOrders()
    {
        var tenant = await TenantAsync();
        await using var read = fixture.CreateContext(tenant.User);

        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery { PageNumber = 1, PageSize = 1 },
            CancellationToken.None
        );

        var order = Assert.Single(page.Value.Items);
        Assert.Equal(2, order.Lines.Count);
        Assert.Equal(2, page.Value.TotalCount);
    }

    /// <summary>
    /// The list only reads: a page of orders, their pieces and the WhatsApp record a row names leave nothing tracked
    /// behind them.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheList_TracksNothingItReads()
    {
        var tenant = await TenantAsync();
        int recordId;
        await using (var seed = fixture.CreateContext(tenant.User))
        {
            var emel = await seed.TrackedOrders.SingleAsync(o => o.Number == 1);
            var record = WhatsAppCustomer.Create(emel.CustomerName, emel.Phone);
            Assert.Equal(emel.CustomerKey, record.Key);
            seed.WhatsAppCustomers.Add(record);
            await seed.SaveChangesAsync();
            recordId = record.Id;
        }

        await using var read = fixture.CreateContext(tenant.User);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery(),
            CancellationToken.None
        );

        Assert.Equal(recordId, page.Value.Items.Single(o => o.Number == 1).CustomerId);
        Assert.Empty(read.ChangeTracker.Entries());
    }

    /// <summary>"Bileklikteki NKC'yi getirme" — the other way round: letters on the necklace do not bring the bracelet.</summary>
    [RequiresDockerFact]
    public async Task Letters_AreLookedFor_OnThePieceTheFiltersChose()
    {
        var tenant = await TenantAsync();

        Assert.Equal("1", await NumbersAsync(tenant, new() { SearchTerm = "H A H" }));
        Assert.Equal("1", await NumbersAsync(tenant, new() { SearchTerm = "hah", ProductKindId = tenant.Kolye }));
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "hah", ProductKindId = tenant.Bileklik }));
        Assert.Equal("2", await NumbersAsync(tenant, new() { SearchTerm = "mpabhs", ProductKindId = tenant.Bileklik }));
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "mpabhs", ProductKindId = tenant.Kolye }));
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "hah", ProductGroupId = tenant.Aile }));
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "hah", ProductId = tenant.Bracelet }));
    }

    /// <summary>"Altını aradım, altından bir sürü şey geldi" — the product's name is not searched.</summary>
    [RequiresDockerFact]
    public async Task TheProductsName_IsNotSearched()
    {
        var tenant = await TenantAsync();

        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "altın" }));
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "kaplama" }));
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "tasma" }));
    }

    /// <summary>The customer, the phone and the number stay the order's: found whatever piece the filters chose.</summary>
    [RequiresDockerFact]
    public async Task TheCustomer_IsFound_WithAnyPieceFilter()
    {
        var tenant = await TenantAsync();

        Assert.Equal("2", await NumbersAsync(tenant, new() { SearchTerm = "berfin", ProductKindId = tenant.Bileklik }));
        Assert.Equal("2", await NumbersAsync(tenant, new() { SearchTerm = "berfin", ProductKindId = tenant.Kolye }));
        Assert.Equal(
            "1,2",
            await NumbersAsync(
                tenant,
                new()
                {
                    SearchTerm = "0532 111",
                    SearchIn = OrderSearchScope.Phone,
                    ProductId = tenant.Bracelet,
                }
            )
        );
    }

    /// <summary>
    /// "Nerede arasın" — Ünal Bey's own case: "nkc" written on Nur's piece, and Cüneyt Dinkçi, whose name holds the same
    /// letters. Narrowed to what is written, the name stops answering. The phone answers only when asked for: its digits
    /// would match any number typed.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSearch_CanBeNarrowedToOnePlace()
    {
        var tenant = await TenantAsync();
        await using (var write = fixture.CreateContext(tenant.User))
        {
            var necklace = await write.OrderCatalogProducts.SingleAsync(p => p.Id == tenant.TasmaKolye);
            write.TrackedOrders.AddRange(
                Order(3, "Cüneyt Dinkçi", Piece(necklace, "A B")),
                Order(4, "Nur Kaya", Piece(necklace, "N K C"))
            );
            await write.SaveChangesAsync();
        }

        Assert.Equal("3,4", await NumbersAsync(tenant, new() { SearchTerm = "nkc" }));
        Assert.Equal(
            "4",
            await NumbersAsync(tenant, new() { SearchTerm = "nkc", SearchIn = OrderSearchScope.Personalization })
        );
        Assert.Equal(
            "3",
            await NumbersAsync(tenant, new() { SearchTerm = "nkc", SearchIn = OrderSearchScope.Customer })
        );
        Assert.Equal("3", await NumbersAsync(tenant, new() { SearchTerm = "3" }));
        Assert.Equal("3", await NumbersAsync(tenant, new() { SearchTerm = "3", SearchIn = OrderSearchScope.Number }));
        Assert.Equal(
            "",
            await NumbersAsync(tenant, new() { SearchTerm = "3", SearchIn = OrderSearchScope.Personalization })
        );
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "0532 111" }));
        Assert.Equal(
            "1,2,3,4",
            await NumbersAsync(tenant, new() { SearchTerm = "0532 111", SearchIn = OrderSearchScope.Phone })
        );
    }

    /// <summary>The parcel's province and district, as the sheet's "ALICI İL" and "ALICI İLÇE" columns narrow it.</summary>
    [RequiresDockerFact]
    public async Task TheProvinceAndDistrict_NarrowTheList()
    {
        var tenant = await TenantAsync();
        await using (var write = fixture.CreateContext(tenant.User))
        {
            var necklace = await write.OrderCatalogProducts.SingleAsync(p => p.Id == tenant.TasmaKolye);
            write.TrackedOrders.AddRange(
                OrderIn(3, "Ayşe Kara", "Ankara", "Keçiören", Piece(necklace, "A")),
                OrderIn(4, "Fatma Ak", "İstanbul", "Beylikdüzü", Piece(necklace, "F"))
            );
            await write.SaveChangesAsync();
        }

        Assert.Equal("3", await NumbersAsync(tenant, new() { City = "Ankara" }));
        Assert.Equal("1,2,4", await NumbersAsync(tenant, new() { City = "İstanbul" }));
        Assert.Equal("4", await NumbersAsync(tenant, new() { City = "İstanbul", District = "Beylikdüzü" }));
        Assert.Equal("", await NumbersAsync(tenant, new() { City = "Ankara", District = "Beylikdüzü" }));
        Assert.Equal(
            "3",
            await NumbersAsync(
                tenant,
                new()
                {
                    City = "Ankara",
                    SearchTerm = "a",
                    ProductKindId = tenant.Kolye,
                }
            )
        );
        // The box never looks at the place — a filter does: "Ordu" or "Adana" would otherwise answer for every name
        // that holds it.
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "keçiören" }));
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "ankara" }));
    }

    /// <summary>
    /// A drawn Bileklik is no order's: Berfin's bracelet is from stock and her necklace is drawn, and the two never make
    /// one piece between them.
    /// </summary>
    [RequiresDockerFact]
    public async Task PieceFilters_DescribeOnePiece()
    {
        var tenant = await TenantAsync();

        Assert.Equal(
            "1",
            await NumbersAsync(tenant, new() { ProductKindId = tenant.Kolye, Fulfilment = CatalogFulfilment.Stock })
        );
        Assert.Equal(
            "2",
            await NumbersAsync(tenant, new() { ProductKindId = tenant.Kolye, Fulfilment = CatalogFulfilment.Drawing })
        );
        Assert.Equal(
            "",
            await NumbersAsync(
                tenant,
                new() { ProductKindId = tenant.Bileklik, Fulfilment = CatalogFulfilment.Drawing }
            )
        );
        Assert.Equal("1", await NumbersAsync(tenant, new() { ProductGroupId = tenant.Tasma }));
        Assert.Equal("2", await NumbersAsync(tenant, new() { ProductGroupId = tenant.Aile }));
    }

    /// <summary>"Tasma'da 14 ürün var, birini seçin" — one product, and only its orders.</summary>
    [RequiresDockerFact]
    public async Task OneProduct_KeepsOnlyItsOrders()
    {
        var tenant = await TenantAsync();

        Assert.Equal("1", await NumbersAsync(tenant, new() { ProductId = tenant.TasmaKolye }));
        Assert.Equal("2", await NumbersAsync(tenant, new() { ProductId = tenant.AileKolye }));
        Assert.Equal("1,2", await NumbersAsync(tenant, new() { ProductId = tenant.Bracelet }));
        Assert.Equal(
            "",
            await NumbersAsync(tenant, new() { ProductId = tenant.AileKolye, ProductKindId = tenant.Bileklik })
        );
    }

    /// <summary>
    /// A chain, a size and a figure are one piece's too. Sevgi's Aile Kolyesi is 60 cm on a Forse chain with a Nazar and
    /// a Kalp; Deniz's Aile Kolyesi is 50 cm, beside a Tasma in 60 cm with a Kalp. "Aile Kolyesi in 60 cm" is Sevgi's
    /// alone, and "a Kalp in 50 cm" is nobody's.
    /// </summary>
    [RequiresDockerFact]
    public async Task AChainASizeAndAFigure_AreThePiecesOwn()
    {
        var tenant = await TenantAsync();
        await using (var write = fixture.CreateContext(tenant.User))
        {
            OrderLineDraft Made(int productId, string size, string? chain, params string[] figures) =>
                new(
                    productId,
                    null,
                    "Kolye",
                    null,
                    1,
                    1000m,
                    new LineAttributes(
                        Choices:
                        [
                            .. figures.Select((f, i) => new LineChoice(LineField.Figure, $"{i + 1}. CHARM", f)),
                            .. chain is null
                                ? []
                                : new[] { new LineChoice(LineField.ChainType, "Zincir Çeşidi", chain) },
                            new LineChoice(LineField.Size, "Zincir Uzunluğu", size),
                        ]
                    )
                );
            write.TrackedOrders.AddRange(
                Order(3, "Sevgi Can", Made(tenant.AileKolye, "60 cm", "Forse", "Nazar", "Kalp")),
                Order(
                    4,
                    "Deniz Er",
                    Made(tenant.AileKolye, "50 cm", null),
                    Made(tenant.TasmaKolye, "60 cm", null, "Kalp")
                )
            );
            await write.SaveChangesAsync();
        }

        Assert.Equal("3,4", await NumbersAsync(tenant, new() { Size = "60 cm" }));
        Assert.Equal("3", await NumbersAsync(tenant, new() { Size = "60 cm", ProductId = tenant.AileKolye }));
        Assert.Equal("3", await NumbersAsync(tenant, new() { ChainType = "Forse" }));
        Assert.Equal("3", await NumbersAsync(tenant, new() { Figure = "Nazar" }));
        Assert.Equal("3,4", await NumbersAsync(tenant, new() { Figure = "Kalp" }));
        Assert.Equal("", await NumbersAsync(tenant, new() { Figure = "Kalp", Size = "50 cm" }));
        Assert.Equal("1,2,3,4", await NumbersAsync(tenant, new() { Size = " " }));

        var deniz = (await ListAsync(tenant, new() { Size = "60 cm" })).Single(o => o.Number == 4);
        Assert.True(deniz.Lines.Single(l => l.CatalogProductId == tenant.TasmaKolye).IsMatch);
        Assert.False(deniz.Lines.Single(l => l.CatalogProductId == tenant.AileKolye).IsMatch);
    }

    /// <summary>
    /// The tenant types the value as it reads it, not as a piece stores it: "60  cm" with two spaces finds "60 cm", "kalp"
    /// finds "KALP", and a chain typed with a stray tab and extra spaces finds the one ikas names with single spaces.
    /// The piece's choices come back in the order they were picked.
    /// </summary>
    [RequiresDockerFact]
    public async Task AFilterValue_IsMatchedWhateverItsSpacingAndCase()
    {
        var tenant = await TenantAsync();
        LineChoice[] picked =
        [
            new(LineField.Size, "Zincir Uzunluğu", "60 cm"),
            new(LineField.Figure, "1. CHARM", "KALP"),
            new(LineField.ChainType, "Zincir Çeşidi", "Singapur ( KALIN ) Zincir"),
        ];
        await using (var write = fixture.CreateContext(tenant.User))
        {
            write.TrackedOrders.Add(
                Order(
                    3,
                    "Sevgi Can",
                    new OrderLineDraft(
                        tenant.AileKolye,
                        null,
                        "Kolye",
                        null,
                        1,
                        1000m,
                        new LineAttributes(Choices: picked)
                    )
                )
            );
            await write.SaveChangesAsync();
        }

        Assert.Equal("3", await NumbersAsync(tenant, new() { Size = "60  cm" }));
        Assert.Equal("3", await NumbersAsync(tenant, new() { Size = " 60 \t cm " }));
        Assert.Equal("3", await NumbersAsync(tenant, new() { Figure = "kalp" }));
        Assert.Equal("3", await NumbersAsync(tenant, new() { ChainType = "Singapur  ( KALIN )\tZincir" }));
        GetTrackedOrdersQuery all = new()
        {
            Size = "60  cm",
            Figure = "kalp",
            ChainType = "Singapur  ( KALIN ) Zincir",
        };
        Assert.Equal("3", await NumbersAsync(tenant, all));
        Assert.Equal("", await NumbersAsync(tenant, new() { Size = "60  mm" }));

        var found = (await ListAsync(tenant, new() { Size = "60  cm" })).Single();
        Assert.Equal(picked, found.Lines.Single().Choices);
    }

    /// <summary>
    /// The sheet has one column a field: a piece with two charms prints "NAZAR, KALP" in Figür, in the order they were
    /// picked, a column the piece holds nothing in stays empty, and the sheet follows the list's filter as typed.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheExport_PrintsOneColumnAField_AndFollowsTheFilter()
    {
        var tenant = await TenantAsync();
        await using (var write = fixture.CreateContext(tenant.User))
        {
            write.TrackedOrders.Add(
                Order(
                    3,
                    "Sevgi Can",
                    new OrderLineDraft(
                        tenant.AileKolye,
                        null,
                        "Kolye",
                        null,
                        1,
                        1000m,
                        new LineAttributes(
                            Choices:
                            [
                                new(LineField.Figure, "1. CHARM", "NAZAR"),
                                new(LineField.Size, "Zincir Uzunluğu", "60 cm"),
                                new(LineField.Figure, "2. CHARM", "KALP"),
                            ]
                        )
                    )
                )
            );
            await write.SaveChangesAsync();
        }
        var sheet = new SheetCells();

        await using var read = fixture.CreateContext(tenant.User);
        var exported = await new ExportTrackedOrdersQueryHandler(
            read,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            sheet,
            sheet
        ).Handle(new ExportTrackedOrdersQuery { Size = "60  cm" }, CancellationToken.None);

        Assert.True(exported.IsSuccess);
        var row = Assert.Single(sheet.Rows);
        Assert.Equal("NAZAR, KALP", row["Export.OrderTracking.Figure"]);
        Assert.Equal("60 cm", row["Export.OrderTracking.Size"]);
        Assert.Null(row["Export.OrderTracking.ChainType"]);
        Assert.Null(row["Export.OrderTracking.Plating"]);
    }

    private static OrderLineDraft Plated(int productId, string size, LineChoice[] platings) =>
        new(
            productId,
            null,
            "Kolye",
            null,
            1,
            1000m,
            new LineAttributes(Choices: [new LineChoice(LineField.Size, "Zincir Uzunluğu", size), .. platings])
        );

    /// <summary>
    /// A plating is one piece's too, and a piece may hold two — the chain's and the charm's. Sevgi's Aile Kolyesi is GOLD
    /// on the chain and ROSE on the charm; Deniz's Aile Kolyesi is GÜMÜŞ beside a GOLD Tasma. Either of Sevgi's finds her,
    /// and "GOLD in 50 cm" is nobody's: Deniz's GOLD is on the Tasma, which is 60 cm.
    /// </summary>
    [RequiresDockerFact]
    public async Task APlating_IsThePiecesOwn_AndEitherOfTwoFindsIt()
    {
        var tenant = await TenantAsync();
        await using (var write = fixture.CreateContext(tenant.User))
        {
            write.TrackedOrders.AddRange(
                Order(
                    3,
                    "Sevgi Can",
                    Plated(
                        tenant.AileKolye,
                        "60 cm",
                        [
                            new(LineField.Plating, "Zincir Kaplaması", "GOLD"),
                            new(LineField.Plating, "Charm Kaplaması", "ROSE"),
                        ]
                    )
                ),
                Order(
                    4,
                    "Deniz Er",
                    Plated(tenant.AileKolye, "50 cm", [new(LineField.Plating, "Kaplama", "GÜMÜŞ")]),
                    Plated(tenant.TasmaKolye, "60 cm", [new(LineField.Plating, "Kaplama", "GOLD")])
                )
            );
            await write.SaveChangesAsync();
        }

        Assert.Equal("3,4", await NumbersAsync(tenant, new() { Plating = "GOLD" }));
        Assert.Equal("3", await NumbersAsync(tenant, new() { Plating = "ROSE" }));
        Assert.Equal("4", await NumbersAsync(tenant, new() { Plating = "GÜMÜŞ" }));
        Assert.Equal("", await NumbersAsync(tenant, new() { Plating = "RODYUM" }));
        Assert.Equal("3,4", await NumbersAsync(tenant, new() { Plating = " gold " }));
        Assert.Equal(
            "3",
            await NumbersAsync(
                tenant,
                new()
                {
                    Plating = "GOLD",
                    Size = "60 cm",
                    ProductId = tenant.AileKolye,
                }
            )
        );
        Assert.Equal("", await NumbersAsync(tenant, new() { Plating = "GOLD", Size = "50 cm" }));
        Assert.Equal("1,2,3,4", await NumbersAsync(tenant, new() { Plating = " " }));

        var deniz = (await ListAsync(tenant, new() { Plating = "GOLD" })).Single(o => o.Number == 4);
        Assert.True(deniz.Lines.Single(l => l.CatalogProductId == tenant.TasmaKolye).IsMatch);
        Assert.False(deniz.Lines.Single(l => l.CatalogProductId == tenant.AileKolye).IsMatch);
    }

    /// <summary>The sheet follows the plating filter as the list does, and prints each plating the piece holds.</summary>
    [RequiresDockerFact]
    public async Task TheExport_FollowsThePlatingFilter()
    {
        var tenant = await TenantAsync();
        await using (var write = fixture.CreateContext(tenant.User))
        {
            write.TrackedOrders.AddRange(
                Order(
                    3,
                    "Sevgi Can",
                    Plated(
                        tenant.AileKolye,
                        "60 cm",
                        [
                            new(LineField.Plating, "Zincir Kaplaması", "GOLD"),
                            new(LineField.Plating, "Charm Kaplaması", "ROSE"),
                        ]
                    )
                ),
                Order(4, "Deniz Er", Plated(tenant.AileKolye, "50 cm", [new(LineField.Plating, "Kaplama", "GÜMÜŞ")]))
            );
            await write.SaveChangesAsync();
        }
        var sheet = new SheetCells();

        await using var read = fixture.CreateContext(tenant.User);
        var exported = await new ExportTrackedOrdersQueryHandler(
            read,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            sheet,
            sheet
        ).Handle(new ExportTrackedOrdersQuery { Plating = "rose" }, CancellationToken.None);

        Assert.True(exported.IsSuccess);
        var row = Assert.Single(sheet.Rows);
        Assert.Equal("GOLD, ROSE", row["Export.OrderTracking.Plating"]);
        Assert.Equal("60 cm", row["Export.OrderTracking.Size"]);
    }

    /// <summary>An export builder that keeps each row's cells under their headers, and builds nothing.</summary>
    private sealed class SheetCells : IExportBuilder
    {
        public List<Dictionary<string, object?>> Rows { get; } = [];

        public byte[] Build<T>(IEnumerable<T> rows, (string Header, Func<T, object?> Selector)[] columns)
        {
            Rows.AddRange(rows.Select(r => columns.ToDictionary(c => c.Header, c => c.Selector(r))));
            return [];
        }
    }

    /// <summary>A stage is one piece's too: Berfin's necklace at the workshop is not her bracelet's stage.</summary>
    [RequiresDockerFact]
    public async Task AStage_IsThePiecesStage()
    {
        var tenant = await TenantAsync();
        await using (var write = fixture.CreateContext(tenant.User))
        {
            var berfin = await write.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 2);
            var necklace = berfin.Lines.Single(l => l.CatalogProductId == tenant.AileKolye);
            Assert.True(berfin.SetLineStage(necklace.Id, tenant.Workshop, "Atölyede", Now).IsSuccess);
            await write.SaveChangesAsync();
        }

        Assert.Equal(
            "2",
            await NumbersAsync(tenant, new() { StageIds = [tenant.Workshop], ProductKindId = tenant.Kolye })
        );
        Assert.Equal(
            "",
            await NumbersAsync(tenant, new() { StageIds = [tenant.Workshop], ProductKindId = tenant.Bileklik })
        );
        Assert.Equal("1", await NumbersAsync(tenant, new() { WithoutStage = true, ProductKindId = tenant.Kolye }));
        Assert.Equal("1,2", await NumbersAsync(tenant, new() { WithoutStage = true, ProductKindId = tenant.Bileklik }));
    }

    /// <summary>
    /// Stages picked together are alternatives of one piece: a piece at any of them answers, and "no stage yet" is one
    /// more alternative — so a kind narrows them as it narrows a single stage, and an empty list asks nothing.
    /// </summary>
    [RequiresDockerFact]
    public async Task SeveralStages_AreAlternativesOfOnePiece()
    {
        var tenant = await TenantAsync();
        await using (var write = fixture.CreateContext(tenant.User))
        {
            // Emel's bracelet is at the polish, Berfin's necklace at the workshop; Emel's necklace has none.
            var emel = await write.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 1);
            var bracelet = emel.Lines.Single(l => l.CatalogProductId == tenant.Bracelet);
            Assert.True(emel.SetLineStage(bracelet.Id, tenant.Polish, "Cilada", Now).IsSuccess);
            var berfin = await write.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 2);
            var necklace = berfin.Lines.Single(l => l.CatalogProductId == tenant.AileKolye);
            Assert.True(berfin.SetLineStage(necklace.Id, tenant.Workshop, "Atölyede", Now).IsSuccess);
            await write.SaveChangesAsync();
        }

        Assert.Equal("1,2", await NumbersAsync(tenant, new() { StageIds = [tenant.Workshop, tenant.Polish] }));
        Assert.Equal("1", await NumbersAsync(tenant, new() { StageIds = [tenant.Polish] }));
        // The necklace is the piece asked: Emel's bracelet at the polish is not a Kolye.
        Assert.Equal(
            "2",
            await NumbersAsync(
                tenant,
                new() { StageIds = [tenant.Workshop, tenant.Polish], ProductKindId = tenant.Kolye }
            )
        );
        // The polish or no stage yet, on the necklace: Emel's has none, Berfin's is at the workshop.
        Assert.Equal(
            "1",
            await NumbersAsync(
                tenant,
                new() { StageIds = [tenant.Polish], WithoutStage = true, ProductKindId = tenant.Kolye }
            )
        );
        Assert.Equal("1,2", await NumbersAsync(tenant, new() { StageIds = [] }));
    }

    /// <summary>
    /// The list's statement is the hot path of the panel: a stage filter not set leaves the stage out of it, whether the
    /// list is empty or absent, and a stage picked puts it in.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnUnsetStageFilter_LeavesTheStageOutOfTheStatement()
    {
        var tenant = await TenantAsync();
        await using var read = fixture.CreateContext(tenant.User);
        string Sql(GetTrackedOrdersQuery query) =>
            read.TrackedOrders.Filter(query, read, DateOnly.FromDateTime(Now.UtcDateTime), null).ToQueryString();

        Assert.DoesNotContain("ProductionStageId", Sql(new()));
        Assert.DoesNotContain("ProductionStageId", Sql(new() { StageIds = [] }));
        Assert.Contains("ProductionStageId", Sql(new() { StageIds = [tenant.Workshop] }));
        Assert.Contains("ProductionStageId", Sql(new() { WithoutStage = true }));
        Assert.Contains("RetiredStageName", Sql(new() { WithoutStage = true }));
    }

    /// <summary>A piece whose stage was deleted is not "no stage yet": it reads the stage's name, with no colour.</summary>
    [RequiresDockerFact]
    public async Task APieceOnADeletedStage_IsNotStageless_AndReadsTheName()
    {
        var tenant = await TenantAsync();
        int necklace;
        await using (var write = fixture.CreateContext(tenant.User))
        {
            var emel = await write.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 1);
            necklace = emel.Lines.Single(l => l.CatalogProductId == tenant.TasmaKolye).Id;
            await write.OnDeletedStageAsync(necklace, "03/11 PUNTA");
        }

        // Fails if: the filter's "no stage yet" still reads ProductionStageId alone.
        Assert.Equal("2", await NumbersAsync(tenant, new() { WithoutStage = true, ProductKindId = tenant.Kolye }));
        // Fails if: TrackedOrderReadModel.Line drops the fallback to RetiredStageName.
        var line = (await ListAsync(tenant, new())).Single(o => o.Number == 1).Lines.Single(l => l.Id == necklace);
        Assert.Equal(("03/11 PUNTA", (int?)null, (StageColor?)null), (line.StageName, line.StageId, line.StageColor));
    }

    /// <summary>The row leads with the piece it was found by, so the screen shows why it came.</summary>
    [RequiresDockerFact]
    public async Task ARow_LeadsWithThePieceItWasFoundBy()
    {
        var tenant = await TenantAsync();

        var berfin = Assert.Single(await ListAsync(tenant, new() { SearchTerm = "mpabhs" }));
        Assert.Equal(tenant.Bracelet, berfin.Lines[0].CatalogProductId);

        var emel = Assert.Single(
            await ListAsync(tenant, new() { ProductKindId = tenant.Bileklik, SearchTerm = "emel" })
        );
        Assert.Equal(tenant.Bracelet, emel.Lines[0].CatalogProductId);

        // Nothing chosen: the pieces in the order they were taken.
        var plain = (await ListAsync(tenant, new())).Single(o => o.Number == 2);
        Assert.Equal(tenant.AileKolye, plain.Lines[0].CatalogProductId);
    }
}
