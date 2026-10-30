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

    private sealed record Shop(
        FakeCurrentUser User,
        int Kolye,
        int Bileklik,
        int Tasma,
        int Aile,
        int TasmaKolye,
        int AileKolye,
        int Bracelet,
        int Workshop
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

    private async Task<Shop> ShopAsync()
    {
        var user = FakeCurrentUser.AShop();
        await using var db = fixture.CreateContext(user);

        var kolye = OrderProductKind.Create("Kolye", 1);
        var bileklik = OrderProductKind.Create("Bileklik", 2);
        db.OrderProductKinds.AddRange(kolye, bileklik);
        var workshop = ProductionStage.Create("Atölyede", 1, false, true);
        db.ProductionStages.Add(workshop);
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

        return new Shop(
            user,
            kolye.Id,
            bileklik.Id,
            tasma.Id,
            aile.Id,
            tasmaKolye.Id,
            aileKolye.Id,
            bracelet.Id,
            workshop.Id
        );
    }

    private async Task<IReadOnlyList<TrackedOrderListItemDto>> ListAsync(Shop shop, GetTrackedOrdersQuery query)
    {
        await using var read = fixture.CreateContext(shop.User);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            query,
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return [.. page.Value.Items];
    }

    /// <summary>The numbers of the orders found, in order: "1,2" — "" for none.</summary>
    private async Task<string> NumbersAsync(Shop shop, GetTrackedOrdersQuery query) =>
        string.Join(',', (await ListAsync(shop, query)).Select(o => o.Number).Order());

    /// <summary>
    /// A row is a piece: the order still lists every piece, and the ones the filter chose are marked, so the shop sees
    /// what brought the order and what else is on it.
    /// </summary>
    [RequiresDockerFact]
    public async Task AMatchedPiece_IsMarked_AndTheOthersAreStillListed()
    {
        var shop = await ShopAsync();

        var emel = (await ListAsync(shop, new GetTrackedOrdersQuery { ProductKindId = shop.Bileklik })).Single(o =>
            o.Number == 1
        );
        Assert.Equal(2, emel.Lines.Count);
        Assert.True(emel.Lines.Single(l => l.ProductName.StartsWith("Harfli Bileklik")).IsMatch);
        Assert.False(emel.Lines.Single(l => l.ProductName.StartsWith("Harfli Tasma")).IsMatch);

        var unfiltered = await ListAsync(shop, new GetTrackedOrdersQuery());
        Assert.All(unfiltered.SelectMany(o => o.Lines), l => Assert.False(l.IsMatch));
    }

    /// <summary>
    /// With no piece filter, the letters alone choose: the bracelet reading "M P A B H S" is marked and Berfin's necklace
    /// is not; an order found by its customer's name was brought by no piece.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASearchAlone_MarksOnlyThePieceHoldingTheLetters()
    {
        var shop = await ShopAsync();

        var berfin = (await ListAsync(shop, new GetTrackedOrdersQuery { SearchTerm = "mpabhs" })).Single();
        Assert.True(berfin.Lines.Single(l => l.ProductName.StartsWith("Harfli Bileklik")).IsMatch);
        Assert.False(berfin.Lines.Single(l => l.ProductName.StartsWith("Aile Kolyesi")).IsMatch);

        var byName = (await ListAsync(shop, new GetTrackedOrdersQuery { SearchTerm = "Berfin" })).Single();
        Assert.All(byName.Lines, l => Assert.False(l.IsMatch));
    }

    /// <summary>
    /// A day is the shop's: an order placed at 00:00 in Istanbul (21:00 UTC the evening before) is that morning's order,
    /// and one placed at 23:00 the evening before is not.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheOrderDay_IsTheShopsDay()
    {
        var shop = await ShopAsync();
        await using (var db = fixture.CreateContext(shop.User))
        {
            var product = await db.OrderCatalogProducts.FirstAsync(p => p.Id == shop.Bracelet);
            // Now − 12 h = 2026-10-20 21:00 UTC = 21.10 00:00 in Istanbul; Now − 13 h = 20.10 23:00 there.
            db.TrackedOrders.AddRange(
                Order(12, "Gece Yarısı", Piece(product, null)),
                Order(13, "Akşam", Piece(product, null))
            );
            await db.SaveChangesAsync();
        }

        var day = new DateOnly(2026, 10, 21);
        Assert.Equal("1,2,12", await NumbersAsync(shop, new GetTrackedOrdersQuery { From = day, To = day }));
        Assert.Equal(
            "13",
            await NumbersAsync(shop, new GetTrackedOrdersQuery { From = day.AddDays(-1), To = day.AddDays(-1) })
        );
    }

    /// <summary>
    /// The period reads the day the shop chose: the order day, the day the order came into the panel, or the day of its
    /// latest step. A piece moved to a stage is a step — the order's own row is not what changed — and a recount of the
    /// customer's orders is none. The row says what the step was, and the list sorts by it.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePeriod_ReadsTheChosenDay()
    {
        var shop = await ShopAsync();
        var staged = Now.AddDays(2);
        await using (var db = fixture.CreateContext(shop.User))
        {
            var emel = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 1);
            Assert.True(emel.SetLinesStage([emel.Lines.First().Id], shop.Workshop, "Atölyede", staged).IsSuccess);
            var berfin = await db.TrackedOrders.SingleAsync(o => o.Number == 2);
            berfin.CountAs(5);
            // Typed five days after it was placed.
            berfin.Created = Now.AddDays(5);
            await db.SaveChangesAsync();
        }

        var orderDay = new DateOnly(2026, 10, 21);
        var stageDay = new DateOnly(2026, 10, 23);
        var typedDay = new DateOnly(2026, 10, 26);
        Assert.Equal("1,2", await NumbersAsync(shop, new GetTrackedOrdersQuery { From = orderDay, To = orderDay }));
        Assert.Equal("", await NumbersAsync(shop, new GetTrackedOrdersQuery { From = stageDay, To = stageDay }));
        Assert.Equal(
            "1",
            await NumbersAsync(
                shop,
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
                shop,
                new GetTrackedOrdersQuery
                {
                    From = typedDay,
                    To = typedDay,
                    DateOf = OrderDate.Added,
                }
            )
        );

        var rows = await ListAsync(shop, new GetTrackedOrdersQuery { OrderBy = "lastActivityAt desc" });
        Assert.Equal([1, 2], rows.Select(o => o.Number));
        Assert.Equal(TrackedOrderEventKind.StageChanged, rows[0].LastActivity.Kind);
        Assert.Equal(staged, rows[0].LastActivity.At);
        Assert.Equal(TrackedOrderEventKind.Created, rows[1].LastActivity.Kind);
        Assert.Equal(Now, rows[1].LastActivity.At);
        Assert.Equal(Now.AddDays(5), rows[1].Created);
    }

    /// <summary>
    /// "Güncellenenler" is an order filter: it finds the orders the shop marked, whatever their pieces are, and the row
    /// says when.
    /// </summary>
    [RequiresDockerFact]
    public async Task UpdatedOnly_FindsMarkedOrders()
    {
        var shop = await ShopAsync();
        await using (var db = fixture.CreateContext(shop.User))
        {
            var emel = await db.TrackedOrders.SingleAsync(o => o.Number == 1);
            Assert.True(emel.SetMarkedUpdated(true, Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        var found = await ListAsync(shop, new GetTrackedOrdersQuery { UpdatedOnly = true });

        Assert.Equal(1, Assert.Single(found).Number);
        Assert.Equal(Now, found[0].MarkedUpdatedAt);
        Assert.All(
            (await ListAsync(shop, new GetTrackedOrdersQuery())).Where(o => o.Number != 1),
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
        var shop = await ShopAsync();
        await using (var db = fixture.CreateContext(shop.User))
        {
            var bracelet = await db.OrderCatalogProducts.SingleAsync(p => p.Id == shop.Bracelet);
            // Emel's order (a Kolye and a Bileklik) and one of a Bileklik alone are marked; Berfin's, with the drawn
            // Kolye, is not.
            db.TrackedOrders.Add(Order(3, "Sude Kara", Piece(bracelet, null)));
            await db.SaveChangesAsync();
            foreach (var order in await db.TrackedOrders.Where(o => o.Number == 1 || o.Number == 3).ToListAsync())
                Assert.True(order.SetMarkedUpdated(true, Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        Assert.Equal("1,3", await NumbersAsync(shop, new() { UpdatedOnly = true }));
        Assert.Equal("1", await NumbersAsync(shop, new() { UpdatedOnly = true, ProductKindId = shop.Kolye }));
        Assert.Equal("1,3", await NumbersAsync(shop, new() { UpdatedOnly = true, ProductKindId = shop.Bileklik }));
        // Berfin's order has the drawn piece but is not marked; Emel's is marked and has none.
        Assert.Equal("2", await NumbersAsync(shop, new() { Fulfilment = CatalogFulfilment.Drawing }));
        Assert.Equal(
            "",
            await NumbersAsync(shop, new() { UpdatedOnly = true, Fulfilment = CatalogFulfilment.Drawing })
        );
    }

    /// <summary>"Havale bekleniyor" is a transfer not yet in: the method and the state, each a filter.</summary>
    [RequiresDockerFact]
    public async Task PaymentFilters_FindAwaitedTransfers()
    {
        var shop = await ShopAsync();
        await using (var db = fixture.CreateContext(shop.User))
        {
            var orders = await db.TrackedOrders.OrderBy(o => o.Number).ToListAsync();
            orders[0].ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Awaiting, Now);
            orders[1].ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Received, Now);
            await db.SaveChangesAsync();
        }

        Assert.Equal(
            "1",
            await NumbersAsync(
                shop,
                new GetTrackedOrdersQuery
                {
                    PaymentMethod = OrderPaymentMethod.BankTransfer,
                    PaymentStatus = OrderPaymentStatus.Awaiting,
                }
            )
        );
        Assert.Equal(
            "1,2",
            await NumbersAsync(shop, new GetTrackedOrdersQuery { PaymentMethod = OrderPaymentMethod.BankTransfer })
        );
    }

    /// <summary>
    /// "Aranacaklar" lists every order holding a call-back day, whichever day — one for the 25th is found on the 21st,
    /// not first on the 25th — and its "due" form only those whose day has come (today or past, on the shop's day).
    /// The row carries the day and how far it is: 0 today, negative once it is overdue. A call that closes the
    /// call-back takes the order off.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACallBack_IsFound_ByTheListAndByItsDueForm_UntilACallClosesIt()
    {
        var shop = await ShopAsync();
        // Now is 21.10 in the shop: Emel's was due on the 19th, Berfin's is on the 25th.
        await RecordCallsAsync(shop, new DateOnly(2026, 10, 19), new DateOnly(2026, 10, 25));

        Assert.Equal("1,2", await NumbersAsync(shop, new GetTrackedOrdersQuery { CallBack = CallBackFilter.Any }));
        Assert.Equal("1", await NumbersAsync(shop, new GetTrackedOrdersQuery { CallBack = CallBackFilter.Due }));
        var rows = await ListAsync(shop, new GetTrackedOrdersQuery());
        Assert.Equal(new DateOnly(2026, 10, 19), rows.Single(o => o.Number == 1).CallBackOn);
        Assert.Equal(-2, rows.Single(o => o.Number == 1).CallBackInDays);
        Assert.Equal(new DateOnly(2026, 10, 25), rows.Single(o => o.Number == 2).CallBackOn);
        Assert.Equal(4, rows.Single(o => o.Number == 2).CallBackInDays);

        await using (var db = fixture.CreateContext(shop.User))
        {
            var orders = await db.TrackedOrders.OrderBy(o => o.Number).ToListAsync();
            // Today is due too; and Berfin's call closes hers.
            orders[0].SetCallBack(new DateOnly(2026, 10, 21), Now);
            Assert.True(orders[1].RecordCall("Aradım, hallettik", CallBackChoice.Done, null, Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        Assert.Equal("1", await NumbersAsync(shop, new GetTrackedOrdersQuery { CallBack = CallBackFilter.Any }));
        Assert.Equal("1", await NumbersAsync(shop, new GetTrackedOrdersQuery { CallBack = CallBackFilter.Due }));
        rows = await ListAsync(shop, new GetTrackedOrdersQuery());
        Assert.Equal(0, rows.Single(o => o.Number == 1).CallBackInDays);
        Assert.Null(rows.Single(o => o.Number == 2).CallBackOn);
        Assert.Null(rows.Single(o => o.Number == 2).CallBackInDays);
    }

    /// <summary>
    /// "Aranacaklar" is a call queue: the soonest call-back first, whenever the order was taken — until the shop picks a
    /// column. Orders of one day keep the id's order, so a page never repeats or skips one; the list without the filter
    /// is still newest first, and the sheet runs the way the list does.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCallBackList_RunsFromTheSoonestDay_UntilAColumnIsChosen()
    {
        var shop = await ShopAsync();
        await RecordCallsAsync(shop, new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 21));

        // Emel's (#1, the newer order) is to be called on the 25th, Berfin's (#2) on the 21st: Berfin's leads.
        var any = new GetTrackedOrdersQuery { CallBack = CallBackFilter.Any };
        Assert.Equal("2,1", await NumbersInOrderAsync(shop, any));
        Assert.Equal("2,1", await SheetOrderAsync(shop, new ExportTrackedOrdersQuery { CallBack = CallBackFilter.Any }));
        // The due form runs the same way, and a column the shop chose wins; with the filter off the list is newest first.
        Assert.Equal("2", await NumbersInOrderAsync(shop, new GetTrackedOrdersQuery { CallBack = CallBackFilter.Due }));
        Assert.Equal("1,2", await NumbersInOrderAsync(shop, any with { OrderBy = "number asc" }));
        Assert.Equal("1,2", await NumbersInOrderAsync(shop, new GetTrackedOrdersQuery()));

        // Both on one day: the id settles it.
        await RecordCallsAsync(shop, new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 25));
        Assert.Equal("1,2", await NumbersInOrderAsync(shop, any));
    }

    /// <summary>One call on each of the shop's two orders, #1 then #2, each setting its call-back to these days.</summary>
    private async Task RecordCallsAsync(Shop shop, DateOnly first, DateOnly second)
    {
        await using var db = fixture.CreateContext(shop.User);
        var orders = await db.TrackedOrders.OrderBy(o => o.Number).ToListAsync();
        Assert.True(orders[0].RecordCall("Arayacağız", CallBackChoice.Set, first, Now).IsSuccess);
        Assert.True(orders[1].RecordCall("Arayacağız", CallBackChoice.Set, second, Now).IsSuccess);
        await db.SaveChangesAsync();
    }

    /// <summary>The numbers of the orders found, as the list puts them: "2,1".</summary>
    private async Task<string> NumbersInOrderAsync(Shop shop, GetTrackedOrdersQuery query) =>
        string.Join(',', (await ListAsync(shop, query)).Select(o => o.Number));

    /// <summary>The numbers of the orders the sheet holds, in the sheet's order — one per order, though it has a row a piece.</summary>
    private async Task<string> SheetOrderAsync(Shop shop, ExportTrackedOrdersQuery query)
    {
        var sheet = new SheetCells();
        await using var read = fixture.CreateContext(shop.User);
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
        var shop = await ShopAsync();
        await using var read = fixture.CreateContext(shop.User);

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
        var shop = await ShopAsync();
        int recordId;
        await using (var seed = fixture.CreateContext(shop.User))
        {
            var emel = await seed.TrackedOrders.SingleAsync(o => o.Number == 1);
            var record = WhatsAppCustomer.Create(emel.CustomerName, emel.Phone);
            Assert.Equal(emel.CustomerKey, record.Key);
            seed.WhatsAppCustomers.Add(record);
            await seed.SaveChangesAsync();
            recordId = record.Id;
        }

        await using var read = fixture.CreateContext(shop.User);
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
        var shop = await ShopAsync();

        Assert.Equal("1", await NumbersAsync(shop, new() { SearchTerm = "H A H" }));
        Assert.Equal("1", await NumbersAsync(shop, new() { SearchTerm = "hah", ProductKindId = shop.Kolye }));
        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "hah", ProductKindId = shop.Bileklik }));
        Assert.Equal("2", await NumbersAsync(shop, new() { SearchTerm = "mpabhs", ProductKindId = shop.Bileklik }));
        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "mpabhs", ProductKindId = shop.Kolye }));
        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "hah", ProductGroupId = shop.Aile }));
        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "hah", ProductId = shop.Bracelet }));
    }

    /// <summary>"Altını aradım, altından bir sürü şey geldi" — the product's name is not searched.</summary>
    [RequiresDockerFact]
    public async Task TheProductsName_IsNotSearched()
    {
        var shop = await ShopAsync();

        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "altın" }));
        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "kaplama" }));
        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "tasma" }));
    }

    /// <summary>The customer, the phone and the number stay the order's: found whatever piece the filters chose.</summary>
    [RequiresDockerFact]
    public async Task TheCustomer_IsFound_WithAnyPieceFilter()
    {
        var shop = await ShopAsync();

        Assert.Equal("2", await NumbersAsync(shop, new() { SearchTerm = "berfin", ProductKindId = shop.Bileklik }));
        Assert.Equal("2", await NumbersAsync(shop, new() { SearchTerm = "berfin", ProductKindId = shop.Kolye }));
        Assert.Equal(
            "1,2",
            await NumbersAsync(
                shop,
                new()
                {
                    SearchTerm = "0532 111",
                    SearchIn = OrderSearchScope.Phone,
                    ProductId = shop.Bracelet,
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
        var shop = await ShopAsync();
        await using (var write = fixture.CreateContext(shop.User))
        {
            var necklace = await write.OrderCatalogProducts.SingleAsync(p => p.Id == shop.TasmaKolye);
            write.TrackedOrders.AddRange(
                Order(3, "Cüneyt Dinkçi", Piece(necklace, "A B")),
                Order(4, "Nur Kaya", Piece(necklace, "N K C"))
            );
            await write.SaveChangesAsync();
        }

        Assert.Equal("3,4", await NumbersAsync(shop, new() { SearchTerm = "nkc" }));
        Assert.Equal(
            "4",
            await NumbersAsync(shop, new() { SearchTerm = "nkc", SearchIn = OrderSearchScope.Personalization })
        );
        Assert.Equal("3", await NumbersAsync(shop, new() { SearchTerm = "nkc", SearchIn = OrderSearchScope.Customer }));
        Assert.Equal("3", await NumbersAsync(shop, new() { SearchTerm = "3" }));
        Assert.Equal("3", await NumbersAsync(shop, new() { SearchTerm = "3", SearchIn = OrderSearchScope.Number }));
        Assert.Equal(
            "",
            await NumbersAsync(shop, new() { SearchTerm = "3", SearchIn = OrderSearchScope.Personalization })
        );
        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "0532 111" }));
        Assert.Equal(
            "1,2,3,4",
            await NumbersAsync(shop, new() { SearchTerm = "0532 111", SearchIn = OrderSearchScope.Phone })
        );
    }

    /// <summary>The parcel's province and district, as the sheet's "ALICI İL" and "ALICI İLÇE" columns narrow it.</summary>
    [RequiresDockerFact]
    public async Task TheProvinceAndDistrict_NarrowTheList()
    {
        var shop = await ShopAsync();
        await using (var write = fixture.CreateContext(shop.User))
        {
            var necklace = await write.OrderCatalogProducts.SingleAsync(p => p.Id == shop.TasmaKolye);
            write.TrackedOrders.AddRange(
                OrderIn(3, "Ayşe Kara", "Ankara", "Keçiören", Piece(necklace, "A")),
                OrderIn(4, "Fatma Ak", "İstanbul", "Beylikdüzü", Piece(necklace, "F"))
            );
            await write.SaveChangesAsync();
        }

        Assert.Equal("3", await NumbersAsync(shop, new() { City = "Ankara" }));
        Assert.Equal("1,2,4", await NumbersAsync(shop, new() { City = "İstanbul" }));
        Assert.Equal("4", await NumbersAsync(shop, new() { City = "İstanbul", District = "Beylikdüzü" }));
        Assert.Equal("", await NumbersAsync(shop, new() { City = "Ankara", District = "Beylikdüzü" }));
        Assert.Equal(
            "3",
            await NumbersAsync(
                shop,
                new()
                {
                    City = "Ankara",
                    SearchTerm = "a",
                    ProductKindId = shop.Kolye,
                }
            )
        );
        // The box never looks at the place — a filter does: "Ordu" or "Adana" would otherwise answer for every name
        // that holds it.
        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "keçiören" }));
        Assert.Equal("", await NumbersAsync(shop, new() { SearchTerm = "ankara" }));
    }

    /// <summary>
    /// A drawn Bileklik is no order's: Berfin's bracelet is from stock and her necklace is drawn, and the two never make
    /// one piece between them.
    /// </summary>
    [RequiresDockerFact]
    public async Task PieceFilters_DescribeOnePiece()
    {
        var shop = await ShopAsync();

        Assert.Equal(
            "1",
            await NumbersAsync(shop, new() { ProductKindId = shop.Kolye, Fulfilment = CatalogFulfilment.Stock })
        );
        Assert.Equal(
            "2",
            await NumbersAsync(shop, new() { ProductKindId = shop.Kolye, Fulfilment = CatalogFulfilment.Drawing })
        );
        Assert.Equal(
            "",
            await NumbersAsync(shop, new() { ProductKindId = shop.Bileklik, Fulfilment = CatalogFulfilment.Drawing })
        );
        Assert.Equal("1", await NumbersAsync(shop, new() { ProductGroupId = shop.Tasma }));
        Assert.Equal("2", await NumbersAsync(shop, new() { ProductGroupId = shop.Aile }));
    }

    /// <summary>"Tasma'da 14 ürün var, birini seçin" — one product, and only its orders.</summary>
    [RequiresDockerFact]
    public async Task OneProduct_KeepsOnlyItsOrders()
    {
        var shop = await ShopAsync();

        Assert.Equal("1", await NumbersAsync(shop, new() { ProductId = shop.TasmaKolye }));
        Assert.Equal("2", await NumbersAsync(shop, new() { ProductId = shop.AileKolye }));
        Assert.Equal("1,2", await NumbersAsync(shop, new() { ProductId = shop.Bracelet }));
        Assert.Equal("", await NumbersAsync(shop, new() { ProductId = shop.AileKolye, ProductKindId = shop.Bileklik }));
    }

    /// <summary>
    /// A chain, a size and a figure are one piece's too. Sevgi's Aile Kolyesi is 60 cm on a Forse chain with a Nazar and
    /// a Kalp; Deniz's Aile Kolyesi is 50 cm, beside a Tasma in 60 cm with a Kalp. "Aile Kolyesi in 60 cm" is Sevgi's
    /// alone, and "a Kalp in 50 cm" is nobody's.
    /// </summary>
    [RequiresDockerFact]
    public async Task AChainASizeAndAFigure_AreThePiecesOwn()
    {
        var shop = await ShopAsync();
        await using (var write = fixture.CreateContext(shop.User))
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
                Order(3, "Sevgi Can", Made(shop.AileKolye, "60 cm", "Forse", "Nazar", "Kalp")),
                Order(4, "Deniz Er", Made(shop.AileKolye, "50 cm", null), Made(shop.TasmaKolye, "60 cm", null, "Kalp"))
            );
            await write.SaveChangesAsync();
        }

        Assert.Equal("3,4", await NumbersAsync(shop, new() { Size = "60 cm" }));
        Assert.Equal("3", await NumbersAsync(shop, new() { Size = "60 cm", ProductId = shop.AileKolye }));
        Assert.Equal("3", await NumbersAsync(shop, new() { ChainType = "Forse" }));
        Assert.Equal("3", await NumbersAsync(shop, new() { Figure = "Nazar" }));
        Assert.Equal("3,4", await NumbersAsync(shop, new() { Figure = "Kalp" }));
        Assert.Equal("", await NumbersAsync(shop, new() { Figure = "Kalp", Size = "50 cm" }));
        Assert.Equal("1,2,3,4", await NumbersAsync(shop, new() { Size = " " }));

        var deniz = (await ListAsync(shop, new() { Size = "60 cm" })).Single(o => o.Number == 4);
        Assert.True(deniz.Lines.Single(l => l.CatalogProductId == shop.TasmaKolye).IsMatch);
        Assert.False(deniz.Lines.Single(l => l.CatalogProductId == shop.AileKolye).IsMatch);
    }

    /// <summary>
    /// The shop types the value as it reads it, not as a piece stores it: "60  cm" with two spaces finds "60 cm", "kalp"
    /// finds "KALP", and a chain typed with a stray tab and extra spaces finds the one ikas names with single spaces.
    /// The piece's choices come back in the order they were picked.
    /// </summary>
    [RequiresDockerFact]
    public async Task AFilterValue_IsMatchedWhateverItsSpacingAndCase()
    {
        var shop = await ShopAsync();
        LineChoice[] picked =
        [
            new(LineField.Size, "Zincir Uzunluğu", "60 cm"),
            new(LineField.Figure, "1. CHARM", "KALP"),
            new(LineField.ChainType, "Zincir Çeşidi", "Singapur ( KALIN ) Zincir"),
        ];
        await using (var write = fixture.CreateContext(shop.User))
        {
            write.TrackedOrders.Add(
                Order(
                    3,
                    "Sevgi Can",
                    new OrderLineDraft(
                        shop.AileKolye,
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

        Assert.Equal("3", await NumbersAsync(shop, new() { Size = "60  cm" }));
        Assert.Equal("3", await NumbersAsync(shop, new() { Size = " 60 \t cm " }));
        Assert.Equal("3", await NumbersAsync(shop, new() { Figure = "kalp" }));
        Assert.Equal("3", await NumbersAsync(shop, new() { ChainType = "Singapur  ( KALIN )\tZincir" }));
        GetTrackedOrdersQuery all = new()
        {
            Size = "60  cm",
            Figure = "kalp",
            ChainType = "Singapur  ( KALIN ) Zincir",
        };
        Assert.Equal("3", await NumbersAsync(shop, all));
        Assert.Equal("", await NumbersAsync(shop, new() { Size = "60  mm" }));

        var found = (await ListAsync(shop, new() { Size = "60  cm" })).Single();
        Assert.Equal(picked, found.Lines.Single().Choices);
    }

    /// <summary>
    /// The sheet has one column a field: a piece with two charms prints "NAZAR, KALP" in Figür, in the order they were
    /// picked, a column the piece holds nothing in stays empty, and the sheet follows the list's filter as typed.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheExport_PrintsOneColumnAField_AndFollowsTheFilter()
    {
        var shop = await ShopAsync();
        await using (var write = fixture.CreateContext(shop.User))
        {
            write.TrackedOrders.Add(
                Order(
                    3,
                    "Sevgi Can",
                    new OrderLineDraft(
                        shop.AileKolye,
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

        await using var read = fixture.CreateContext(shop.User);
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
        var shop = await ShopAsync();
        await using (var write = fixture.CreateContext(shop.User))
        {
            var berfin = await write.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 2);
            var necklace = berfin.Lines.Single(l => l.CatalogProductId == shop.AileKolye);
            Assert.True(berfin.SetLineStage(necklace.Id, shop.Workshop, "Atölyede", Now).IsSuccess);
            await write.SaveChangesAsync();
        }

        Assert.Equal("2", await NumbersAsync(shop, new() { StageId = shop.Workshop, ProductKindId = shop.Kolye }));
        Assert.Equal("", await NumbersAsync(shop, new() { StageId = shop.Workshop, ProductKindId = shop.Bileklik }));
        Assert.Equal("1", await NumbersAsync(shop, new() { WithoutStage = true, ProductKindId = shop.Kolye }));
        Assert.Equal("1,2", await NumbersAsync(shop, new() { WithoutStage = true, ProductKindId = shop.Bileklik }));
    }

    /// <summary>The row leads with the piece it was found by, so the screen shows why it came.</summary>
    [RequiresDockerFact]
    public async Task ARow_LeadsWithThePieceItWasFoundBy()
    {
        var shop = await ShopAsync();

        var berfin = Assert.Single(await ListAsync(shop, new() { SearchTerm = "mpabhs" }));
        Assert.Equal(shop.Bracelet, berfin.Lines[0].CatalogProductId);

        var emel = Assert.Single(await ListAsync(shop, new() { ProductKindId = shop.Bileklik, SearchTerm = "emel" }));
        Assert.Equal(shop.Bracelet, emel.Lines[0].CatalogProductId);

        // Nothing chosen: the pieces in the order they were taken.
        var plain = (await ListAsync(shop, new())).Single(o => o.Number == 2);
        Assert.Equal(shop.AileKolye, plain.Lines[0].CatalogProductId);
    }
}
