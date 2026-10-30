using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrderTerms;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The notes the drawer edits in place. The payment note is picked from the tenant's own list, never typed — so the
/// order list filters by it exactly; a note an order already holds stays when the list drops it. The gift note is the
/// tenant's on a WhatsApp order and the web shop's on a web one.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderNotesTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 9, 0, 0, TimeSpan.Zero);
    private const string Havale = "Görselden sonra havale bekleniyor";

    private sealed class Bus : IOrderArrivalBus
    {
        public ChannelReader<OrderArrival> Subscribe(int tenantId) => throw new NotSupportedException();

        public void Unsubscribe(int tenantId, ChannelReader<OrderArrival> reader) => throw new NotSupportedException();

        public void Publish(int tenantId, OrderArrival arrival) { }
    }

    private Task<FakeCurrentUser> TenantAsync(params string[] paymentNotes) => TenantAsync(paymentNotes, []);

    private async Task<FakeCurrentUser> TenantAsync(string[] paymentNotes, string[] platings)
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        var product = OrderCatalogProduct.FromChannel("p-1");
        product.TakeChannel("Harf Kolye", null, 1000m, null, true, []);
        db.OrderCatalogProducts.Add(product);
        var settings = OrderTrackingSettings.Start(Now);
        settings.SetChoices(platings, paymentNotes, [], [], OrderTrackingSettings.DefaultDuplicateWindowDays);
        db.OrderTrackingSettings.Add(settings);
        await db.SaveChangesAsync();
        return tenant;
    }

    private async Task<Result<int>> EnterAsync(
        FakeCurrentUser tenant,
        string? paymentNote,
        string? giftNote = null,
        string? plating = null,
        string? platingOption = null
    )
    {
        await using var write = fixture.CreateContext(tenant);
        var product = await write.OrderCatalogProducts.FirstAsync();
        return await new CreateTrackedOrderCommandHandler(
            write,
            tenant,
            new Bus(),
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(
            new CreateTrackedOrderCommand
            {
                CustomerName = "Ayşe Yılmaz",
                Phone = "0532 000 11 22",
                City = "Kocaeli",
                District = "Derince",
                AddressLine = "Çınarlı mah.",
                PaymentNote = paymentNote,
                GiftNote = giftNote,
                Lines =
                [
                    new TrackedOrderLineRequest(
                        null,
                        product.Id,
                        1,
                        1000m,
                        null,
                        [new(LineField.Plating, platingOption, plating)],
                        false
                    ),
                ],
            },
            CancellationToken.None
        );
    }

    private async Task<Result> SetNoteAsync(
        FakeCurrentUser tenant,
        int orderId,
        string? paymentNote,
        string? giftNote = null
    )
    {
        await using var write = fixture.CreateContext(tenant);
        return await new UpdateTrackedOrderTermsCommandHandler(
            write,
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(
            new UpdateTrackedOrderTermsCommand(orderId, null, false, null, paymentNote, giftNote),
            CancellationToken.None
        );
    }

    [RequiresDockerFact]
    public async Task ANoteFromTheList_IsTaken_AndOneNotOnIt_IsRefused()
    {
        var tenant = await TenantAsync(Havale);

        Assert.True((await EnterAsync(tenant, Havale)).IsSuccess);
        Assert.True((await EnterAsync(tenant, null)).IsSuccess);
        var typed = await EnterAsync(tenant, "Elle yazılmış not");

        Assert.True(typed.IsFailure);
        Assert.Contains("PaymentNote", typed.Error.ValidationErrors!.Keys);
    }

    [RequiresDockerFact]
    public async Task ANoteTheListDropped_StaysOnItsOrder_ButIsPickedNoMore()
    {
        var tenant = await TenantAsync(Havale);
        var orderId = (await EnterAsync(tenant, Havale)).Value;
        await using (var db = fixture.CreateContext(tenant))
        {
            (await db.OrderTrackingSettings.SingleAsync()).SetChoices(
                [],
                ["Kapıda nakit alınacak"],
                [],
                [],
                OrderTrackingSettings.DefaultDuplicateWindowDays
            );
            await db.SaveChangesAsync();
        }

        Assert.True((await SetNoteAsync(tenant, orderId, Havale)).IsSuccess);
        var other = await EnterAsync(tenant, Havale);
        Assert.Contains("PaymentNote", other.Error.ValidationErrors!.Keys);
        var changed = await SetNoteAsync(tenant, orderId, "Elle yazılmış not");
        Assert.Contains("PaymentNote", changed.Error.ValidationErrors!.Keys);
    }

    [RequiresDockerFact]
    public async Task TheList_FiltersByThePaymentNote_AndShowsTheGiftNote()
    {
        var tenant = await TenantAsync(Havale, "Kapıda nakit alınacak");
        var waiting = (await EnterAsync(tenant, Havale, giftNote: "İyi ki doğdun")).Value;
        await EnterAsync(tenant, "Kapıda nakit alınacak");
        await EnterAsync(tenant, null);

        await using var read = fixture.CreateContext(tenant);
        var page = (
            await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
                new GetTrackedOrdersQuery { PaymentNote = Havale },
                CancellationToken.None
            )
        ).Value;

        var only = Assert.Single(page.Items);
        Assert.Equal(waiting, only.Id);
        Assert.Equal("İyi ki doğdun", only.GiftNote);
    }

    [RequiresDockerFact]
    public async Task AWhatsAppOrdersGiftNote_IsChangedWithTheOtherNotes()
    {
        var tenant = await TenantAsync(Havale);
        var orderId = (await EnterAsync(tenant, null)).Value;

        Assert.True((await SetNoteAsync(tenant, orderId, null, "  Mutlu yıllar  ")).IsSuccess);

        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.Include(o => o.Events).SingleAsync(o => o.Id == orderId);
        Assert.Equal("Mutlu yıllar", order.GiftNote);
        Assert.Contains(order.Events, e => e.Kind == TrackedOrderEventKind.Edited && e.Detail == "Notes");
    }

    [RequiresDockerFact]
    public async Task AWebOrdersGiftNote_IsTheWebShops_AndIgnoredWithTheTerms()
    {
        var tenant = await TenantAsync(Havale);
        int orderId;
        await using (var db = fixture.CreateContext(tenant))
        {
            var web = TrackedOrder.Import(
                901,
                new ChannelOrder(
                    "ikas-1",
                    "4410",
                    Now,
                    new OrderCustomer("Ayşe Yılmaz", "+905320001122", "İstanbul", "Avcılar", "Merkez mah."),
                    [
                        new OrderLineDraft(
                            null,
                            "p-1",
                            "Harf Kolye",
                            null,
                            1,
                            1000m,
                            new LineAttributes("A"),
                            ExternalLineId: "l-1"
                        ),
                    ],
                    60m,
                    1060m,
                    OrderPaymentMethod.CreditCard,
                    "İyi ki doğdun",
                    null,
                    1,
                    TrackedOrderStatus.Open,
                    new OrderShipment(null, null, null, null, null),
                    null,
                    Now
                ),
                Now
            );
            db.TrackedOrders.Add(web);
            await db.SaveChangesAsync();
            orderId = web.Id;
        }

        // The drawer sends the gift note it read; the sync may have changed it since. The terms are saved, the gift note
        // stays the web shop's, and the order is not marked.
        Assert.True((await SetNoteAsync(tenant, orderId, Havale, "Başka bir not")).IsSuccess);

        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == orderId);
        Assert.Equal(Havale, order.PaymentNote);
        Assert.Equal("İyi ki doğdun", order.GiftNote);
        Assert.Null(order.MarkedUpdatedAt);
    }

    /// <summary>
    /// A piece whose product the web shop sells in no plating takes one from the tenant's own list — picked, never
    /// typed. The list is read in the one spelling a piece stores: the tenant wrote "22  K" with two spaces, the piece
    /// holds "22 K", and the two are one plating.
    /// </summary>
    [RequiresDockerFact]
    public async Task APlating_TheProductDoesNotSell_IsPickedFromTheTenantsList()
    {
        var tenant = await TenantAsync([], ["GOLD", "22  K"]);

        Assert.True((await EnterAsync(tenant, null, plating: "GOLD")).IsSuccess);
        Assert.True((await EnterAsync(tenant, null)).IsSuccess);
        var spaced = await EnterAsync(tenant, null, plating: "22 K");
        var typed = await EnterAsync(tenant, null, plating: "Elle yazılmış kaplama");

        Assert.True(spaced.IsSuccess);
        await using (var read = fixture.CreateContext(tenant))
            Assert.Equal(
                ["22 K"],
                (await read.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == spaced.Value))
                    .Lines.Single()
                    .ValuesOf(LineField.Plating)
            );
        Assert.Equal(["Lines[0].Choices[0].Value"], typed.Error.ValidationErrors!.Keys);
        Assert.Equal(
            ["Validation.OrderTracking.Plating.NotListed"],
            typed.Error.ValidationErrors["Lines[0].Choices[0].Value"]
        );
    }

    /// <summary>
    /// A product the web shop sells in platings takes its plating from that option, not from the tenant's list: "GOLD"
    /// with no option is refused and told the option's values; the option's own value is taken.
    /// </summary>
    [RequiresDockerFact]
    public async Task APlating_TheProductSells_IsPickedFromItsOption()
    {
        var tenant = await TenantAsync([], ["GOLD"]);
        await using (var owner = fixture.CreateContext(tenant))
        {
            var product = await owner.OrderCatalogProducts.SingleAsync();
            product.TakeChannel(
                "Harf Kolye",
                null,
                1000m,
                null,
                true,
                [new CatalogVariant { Name = "Kaplama Rengi", Values = ["Sarı", "Rose"] }]
            );
            owner.VariantFieldMappings.Add(VariantFieldMapping.Create("Kaplama Rengi", LineField.Plating));
            await owner.SaveChangesAsync();
        }

        var fromTheList = await EnterAsync(tenant, null, plating: "GOLD");
        var fromTheOption = await EnterAsync(tenant, null, plating: "Rose", platingOption: "Kaplama Rengi");

        Assert.Equal(["Lines[0].Choices[0].Value"], fromTheList.Error.ValidationErrors!.Keys);
        Assert.Equal(
            ["Validation.OrderTracking.Value.NotOffered"],
            fromTheList.Error.ValidationErrors["Lines[0].Choices[0].Value"]
        );
        Assert.True(fromTheOption.IsSuccess);
    }
}
