using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.MarkUpdated;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The edit form on a web order: the tenant sets right what the web shop sent — the pieces' letters, the total — and
/// the order is the panel's from then on. The pieces keep the web shop's own line id (an order handed back to ikas
/// matches them by it, and a piece it does not know again is added anew, its production stage lost), and no WhatsApp
/// customer record is made for the web customer.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class WebOrderEditTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private sealed record Web(FakeCurrentUser Tenant, int OrderId, int LineId, int ProductId);

    /// <summary>
    /// A web order of one piece (the web shop's line "L1") — one the catalogue knows, or one it never did — holding the
    /// choices given, none by default; the tenant's own platings, when given.
    /// </summary>
    private async Task<Web> ImportedAsync(
        bool inCatalogue = true,
        OrderCustomer? customer = null,
        IReadOnlyList<LineChoice>? choices = null,
        IReadOnlyList<string>? platings = null
    )
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        var product = OrderCatalogProduct.FromChannel("p-1");
        product.TakeChannel("Harf Kolye", null, 1000m, null, true, []);
        db.OrderCatalogProducts.Add(product);
        if (platings is not null)
        {
            var settings = OrderTrackingSettings.Start(Now);
            settings.SetChoices(platings, [], OrderTrackingSettings.DefaultDuplicateWindowDays);
            db.OrderTrackingSettings.Add(settings);
        }
        await db.SaveChangesAsync();

        var order = TrackedOrder.Import(
            700,
            new ChannelOrder(
                "ikas-" + Guid.NewGuid().ToString("N")[..8],
                "4700",
                Now.AddDays(-2),
                customer ?? new OrderCustomer("Ayşe Yılmaz", "+905320001122", "İstanbul", "Avcılar", "Merkez mah."),
                [
                    new OrderLineDraft(
                        inCatalogue ? product.Id : null,
                        "p-1",
                        "Harf Kolye",
                        null,
                        1,
                        1000m,
                        new LineAttributes("A", choices),
                        ExternalLineId: "L1"
                    ),
                ],
                0m,
                1000m,
                OrderPaymentMethod.CashOnDelivery,
                null,
                null,
                1,
                TrackedOrderStatus.Open,
                new OrderShipment(null, null, null, null, null),
                null,
                Now.AddDays(-1)
            ),
            Now.AddDays(-2)
        );
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return new Web(tenant, order.Id, order.Lines.Single().Id, product.Id);
    }

    /// <summary>
    /// The order's own values sent back as the form would — the letters, the total and the switch the caller sets, and
    /// the customer's name and phone when the caller sets them right.
    /// </summary>
    private async Task<Result> EditAsync(
        Web web,
        string letters,
        decimal? total = null,
        bool markUpdated = false,
        bool inCatalogue = true,
        string? name = null,
        string? phone = null
    )
    {
        var form = await FormAsync(web, letters, total, markUpdated, inCatalogue, name, phone);
        await using var write = fixture.CreateContext(web.Tenant);
        return await new UpdateTrackedOrderCommandHandler(
            write,
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(form, CancellationToken.None);
    }

    /// <summary>The form <see cref="EditAsync"/> sends.</summary>
    private async Task<UpdateTrackedOrderCommand> FormAsync(
        Web web,
        string letters,
        decimal? total = null,
        bool markUpdated = false,
        bool inCatalogue = true,
        string? name = null,
        string? phone = null
    )
    {
        await using var read = fixture.CreateContext(web.Tenant);
        var order = await read.TrackedOrders.AsNoTracking().SingleAsync(o => o.Id == web.OrderId);
        return new UpdateTrackedOrderCommand
        {
            Id = web.OrderId,
            CustomerName = name ?? order.CustomerName,
            Phone = phone ?? order.Phone,
            City = order.City,
            District = order.District,
            AddressLine = order.AddressLine,
            PaymentMethod = order.PaymentMethod,
            PaymentStatus = order.PaymentStatus,
            PaymentNote = await read.PaymentNoteWordsAsync(order.PaymentNoteId),
            ShippingFee = order.ShippingFee,
            GiftNote = order.GiftNote,
            Note = order.Note,
            SpecialShipDate = order.SpecialShipDate,
            IsUrgent = order.IsUrgent,
            Total = total,
            MarkUpdated = markUpdated,
            Lines =
            [
                new TrackedOrderLineRequest(
                    web.LineId,
                    inCatalogue ? web.ProductId : null,
                    1,
                    1000m,
                    letters,
                    null,
                    false
                ),
            ],
        };
    }

    /// <summary>
    /// ikas's customer is taken as it stands — here an address abroad and no phone, which the form's rules refuse. A save
    /// that leaves them alone passes the rules, keeps them unrespelt and marks nothing; a field the tenant changes is
    /// checked like any other.
    /// </summary>
    [RequiresDockerFact]
    public async Task IkasCustomerTheRulesWouldRefuse_PassesUntouched_AndIsKeptAsIs()
    {
        var web = await ImportedAsync(
            customer: new OrderCustomer("John Smith", "", "London", "Westminster", "1 High St")
        );
        var form = await FormAsync(web, "A") with { IsUrgent = true };
        await using (var check = fixture.CreateContext(web.Tenant))
        {
            var validator = new UpdateTrackedOrderCommandValidator(
                new FakeLocalizer(),
                new FixedTimeProvider(Now),
                check
            );
            (await validator.TestValidateAsync(form)).ShouldNotHaveAnyValidationErrors();
            var changed = await validator.TestValidateAsync(form with { City = "Paris" });
            changed.ShouldHaveValidationErrorFor(x => x.City);
            changed.ShouldNotHaveValidationErrorFor(x => x.Phone);
        }

        await using (var write = fixture.CreateContext(web.Tenant))
        {
            var edited = await new UpdateTrackedOrderCommandHandler(
                write,
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(form, CancellationToken.None);
            Assert.True(edited.IsSuccess);
        }

        await using var read = fixture.CreateContext(web.Tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == web.OrderId);
        Assert.Equal(("", "London", "Westminster"), (order.Phone, order.City, order.District));
        Assert.True(order.IsUrgent);
        Assert.Null(order.MarkedUpdatedAt);
    }

    /// <summary>
    /// The pieces keep the web shop's line id, and the total is the figure the tenant typed — never the pieces summed. The
    /// letters changed what the web shop owns, so the order marks itself; and a web customer gets no WhatsApp record.
    /// </summary>
    [RequiresDockerFact]
    public async Task AWebOrderEdited_KeepsItsIkasLineId_AndTotal()
    {
        var web = await ImportedAsync();

        var edited = await EditAsync(web, "B", total: 1376.55m);
        Assert.True(edited.IsSuccess);

        await using var read = fixture.CreateContext(web.Tenant);
        var order = await read.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == web.OrderId);
        var line = Assert.Single(order.Lines);
        Assert.Equal(web.LineId, line.Id);
        Assert.Equal("L1", line.ExternalLineId);
        Assert.Equal("B", line.Personalization);
        Assert.Equal(1376.55m, order.Total);
        Assert.Equal(Now, order.MarkedUpdatedAt);
        Assert.Null(order.CustomerId);
        Assert.Equal(0, await read.WhatsAppCustomers.CountAsync());
    }

    /// <summary>
    /// A web customer set right on the order is that order's alone: the WhatsApp customer the tenant holds under the old name
    /// and phone is another person's record as far as this edit goes — neither renamed, nor given this order's address, nor
    /// joined to the order, and no record is made for the new name.
    /// </summary>
    [RequiresDockerFact]
    public async Task AWebCustomerSetRight_LeavesTheWhatsAppRecordOfTheOldKeyAlone()
    {
        var web = await ImportedAsync();
        int recordId;
        await using (var seed = fixture.CreateContext(web.Tenant))
        {
            var placed = await seed.TrackedOrders.SingleAsync(o => o.Id == web.OrderId);
            var record = WhatsAppCustomer.Create(placed.CustomerName, placed.Phone);
            record.SetAddress("Ankara", "Çankaya", "Eski adres 5", Now.AddDays(-3));
            seed.WhatsAppCustomers.Add(record);
            await seed.SaveChangesAsync();
            Assert.Equal(placed.CustomerKey, record.Key);
            recordId = record.Id;
        }

        var edited = await EditAsync(web, "A", name: "Ayşe Yıldız", phone: "+905320009988");
        Assert.True(edited.IsSuccess);

        await using var read = fixture.CreateContext(web.Tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == web.OrderId);
        Assert.Equal(("Ayşe Yıldız", "+905320009988"), (order.CustomerName, order.Phone));
        Assert.Null(order.CustomerId);
        var kept = await read.WhatsAppCustomers.SingleAsync();
        Assert.Equal(recordId, kept.Id);
        Assert.Equal(("Ayşe Yılmaz", "+905320001122"), (kept.Name, kept.Phone));
        Assert.Equal(("Ankara", "Çankaya", "Eski adres 5"), (kept.City, kept.District, kept.AddressLine));
        Assert.Equal(Now.AddDays(-3), kept.AddressAt);
    }

    /// <summary>A piece the catalogue never knew stays the product it is — and keeps its line id as well.</summary>
    [RequiresDockerFact]
    public async Task APieceTheCatalogueNeverKnew_KeepsItsIkasLineId()
    {
        var web = await ImportedAsync(inCatalogue: false);

        var edited = await EditAsync(web, "B", inCatalogue: false);
        Assert.True(edited.IsSuccess);

        await using var read = fixture.CreateContext(web.Tenant);
        var line = await read.TrackedOrders.Where(o => o.Id == web.OrderId).SelectMany(o => o.Lines).SingleAsync();
        Assert.Equal("L1", line.ExternalLineId);
        Assert.Null(line.CatalogProductId);
        Assert.Equal("B", line.Personalization);
    }

    /// <summary>
    /// A piece the catalogue never knew is checked as a product sold in no option: the plating the form's box offers —
    /// the tenant's own list — is taken, in place of the one the web shop sent; what else it holds stays, the
    /// web shop's gift-wrap option (no column's) too.
    /// </summary>
    [RequiresDockerFact]
    public async Task APieceTheCatalogueNeverKnew_TakesAPlatingFromTheTenantsList()
    {
        LineChoice length = new(LineField.Size, "Zincir Uzunluğu", "50 cm");
        LineChoice wrap = new(LineField.Ignored, "Hediye Paketi", "Kutulu");
        var web = await ImportedAsync(
            inCatalogue: false,
            choices: [length, new(LineField.Plating, "Kaplama", "ALTIN"), wrap],
            platings: ["ALTIN", "GÜMÜŞ"]
        );

        var edited = await SendChoicesAsync(
            web,
            [new(LineField.Size, "Zincir Uzunluğu", "50 cm"), new(LineField.Plating, null, "GÜMÜŞ")]
        );

        Assert.True(edited.IsSuccess);
        Assert.Equal([length, new(LineField.Plating, null, "GÜMÜŞ"), wrap], await ChoicesAsync(web));
    }

    /// <summary>
    /// A piece the catalogue never knew takes no other new choice, and is not saved without a word: a figure, a second
    /// length under the option that holds one, a plating off the tenant's list — each is named by its place, and the piece
    /// is left as it was.
    /// </summary>
    [RequiresDockerFact]
    public async Task APieceTheCatalogueNeverKnew_RefusesAnyOtherNewChoice()
    {
        LineChoice length = new(LineField.Size, "Zincir Uzunluğu", "50 cm");
        LineChoice wrap = new(LineField.Ignored, "Hediye Paketi", "Kutulu");
        var web = await ImportedAsync(inCatalogue: false, choices: [length, wrap], platings: ["ALTIN"]);

        var edited = await SendChoicesAsync(
            web,
            [
                new(LineField.Size, "Zincir Uzunluğu", "50 cm"),
                new(LineField.Size, "Zincir Uzunluğu", "60 cm"),
                new(LineField.Figure, "1. CHARM", "KALP"),
                new(LineField.Plating, null, "BRONZ"),
            ]
        );

        Assert.True(edited.IsFailure);
        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["Lines[0].Choices[1].Value"] = ["Validation.OrderTracking.Choice.OnePerOption"],
                ["Lines[0].Choices[2].Value"] = ["Validation.OrderTracking.Value.NotSold"],
                ["Lines[0].Choices[3].Value"] = ["Validation.OrderTracking.Plating.NotListed"],
            },
            edited.Error.ValidationErrors
        );
        Assert.Equal([length, wrap], await ChoicesAsync(web));
    }

    /// <summary>The order's own form, its one piece sending the choices given.</summary>
    private async Task<Result> SendChoicesAsync(Web web, IReadOnlyList<TrackedOrderLineChoiceRequest> choices)
    {
        var form = await FormAsync(web, "A", inCatalogue: false);
        await using var write = fixture.CreateContext(web.Tenant);
        return await new UpdateTrackedOrderCommandHandler(
            write,
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(form with { Lines = [form.Lines[0] with { Choices = choices }] }, CancellationToken.None);
    }

    private async Task<IReadOnlyList<LineChoice>> ChoicesAsync(Web web)
    {
        await using var read = fixture.CreateContext(web.Tenant);
        var line = await read.TrackedOrders.Where(o => o.Id == web.OrderId).SelectMany(o => o.Lines).SingleAsync();
        return line.ChoicesInOrder();
    }

    /// <summary>
    /// The form's switch reaches the order: a save that changes nothing hands a marked web order back to ikas, and marks
    /// an unmarked one.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSwitch_ReachesAWebOrder_WhenTheSaveChangesNothing()
    {
        var web = await ImportedAsync();

        Assert.True((await EditAsync(web, "A", markUpdated: true)).IsSuccess);
        await using (var marked = fixture.CreateContext(web.Tenant))
            Assert.Equal(Now, (await marked.TrackedOrders.SingleAsync(o => o.Id == web.OrderId)).MarkedUpdatedAt);

        Assert.True((await EditAsync(web, "A", markUpdated: false)).IsSuccess);
        await using var cleared = fixture.CreateContext(web.Tenant);
        Assert.Null((await cleared.TrackedOrders.SingleAsync(o => o.Id == web.OrderId)).MarkedUpdatedAt);
    }

    [RequiresDockerFact]
    public async Task MarkTrackedOrderUpdated_SetsAndClears()
    {
        var web = await ImportedAsync();

        await using (var set = fixture.CreateContext(web.Tenant))
        {
            var marked = await new MarkTrackedOrderUpdatedCommandHandler(set, new FixedTimeProvider(Now)).Handle(
                new MarkTrackedOrderUpdatedCommand(web.OrderId, true),
                CancellationToken.None
            );
            Assert.True(marked.IsSuccess);
        }
        await using (var read = fixture.CreateContext(web.Tenant))
            Assert.Equal(Now, (await read.TrackedOrders.SingleAsync(o => o.Id == web.OrderId)).MarkedUpdatedAt);

        await using (var clear = fixture.CreateContext(web.Tenant))
        {
            var cleared = await new MarkTrackedOrderUpdatedCommandHandler(clear, new FixedTimeProvider(Now)).Handle(
                new MarkTrackedOrderUpdatedCommand(web.OrderId, false),
                CancellationToken.None
            );
            Assert.True(cleared.IsSuccess);
        }
        await using (var read = fixture.CreateContext(web.Tenant))
            Assert.Null((await read.TrackedOrders.SingleAsync(o => o.Id == web.OrderId)).MarkedUpdatedAt);
    }

    [RequiresDockerFact]
    public async Task MarkTrackedOrderUpdated_RefusesAnUnknownOrder()
    {
        var web = await ImportedAsync();
        await using var write = fixture.CreateContext(web.Tenant);

        var marked = await new MarkTrackedOrderUpdatedCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new MarkTrackedOrderUpdatedCommand(web.OrderId + 1_000_000, true),
            CancellationToken.None
        );

        Assert.Equal(OrderTrackingErrors.OrderNotFound, marked.Error);
    }
}
