using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Application.Notifications.GetList;
using KuyumSmart.Application.Transfers.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace KuyumSmart.Tests.Notifications;

/// <summary>
/// A notification's payload: kept in its row as the shape its type carries, and handed to the bell typed — never as
/// a string of JSON for the browser to parse and guess the members of.
/// </summary>
public class NotificationPayloadTests
{
    // Plain ASCII on purpose: several tests below read the JSON as text, and the serializer writes any other letter
    // as an escape — true to the wire, and unreadable in an assertion.
    private static readonly TransferNotificationPayload ProductTransfer = new(3, 4, 12, "Merkez", "Sube", "Ali Kaya");
    private static readonly VaultTransferNotificationPayload KasaTransfer = new(1, 2, "Kasa", "Vitrin", 3, "Ali Kaya");
    private static readonly InvoiceNotIssuedPayload RefusedOrder = new(
        "ord-1",
        null,
        "1042",
        InvoiceStatus.Failed,
        "1200",
        "Refused"
    );
    private static readonly AutoInvoicingHaltedPayload Halted = new(AutoIssueHalt.IkasConnection);
    private static readonly ComplianceReviewPayload Review = new(7);
    private static readonly ComplianceListUnavailablePayload ListDown = new(DateTimeOffset.UnixEpoch);
    private static readonly InvoicedOrderClosedPayload Refunded = new(
        "ord-1",
        "1042",
        "KGA2026000000001",
        OrderClosure.PartiallyRefunded
    );

    /// <summary>One notification of every type, each with the payload a sender would give it.</summary>
    public static TheoryData<NotificationType, NotificationPayload> OfEveryType =>
        new()
        {
            { NotificationType.TransferRequestCreated, ProductTransfer },
            { NotificationType.TransferRequestApproved, ProductTransfer },
            { NotificationType.TransferRequestRejected, ProductTransfer },
            { NotificationType.VaultTransferCreated, KasaTransfer },
            { NotificationType.VaultTransferApproved, KasaTransfer },
            { NotificationType.VaultTransferRejected, KasaTransfer },
            { NotificationType.VaultTransferCancelled, KasaTransfer },
            { NotificationType.OrderNotInvoiced, RefusedOrder },
            { NotificationType.AutoInvoicingHalted, Halted },
            { NotificationType.ComplianceReviewRequested, Review },
            { NotificationType.ComplianceListUnavailable, ListDown },
            { NotificationType.InvoicedOrderClosed, Refunded },
        };

    /// <summary>The serializer every response goes out through, as the app configures it.</summary>
    private static JsonSerializerOptions Wire()
    {
        var services = new ServiceCollection();
        services.AddJsonDefaults();
        return services.BuildServiceProvider().GetRequiredService<IOptions<HttpJsonOptions>>().Value.SerializerOptions;
    }

    [Fact]
    public void EveryType_CarriesAShape_AndTheShapesAreExactlyTheOnesTheWireKnows()
    {
        // A type added to the enum fails here until it is given a shape; a shape added to the wire's list and carried
        // by no type — or carried and not listed, which the serializer would refuse to write — fails here too.
        var carried = Enum.GetValues<NotificationType>()
            .Select(NotificationPayloads.ShapeOf)
            .Distinct()
            .OrderBy(t => t.Name);
        var known = typeof(NotificationPayload)
            .GetCustomAttributes<JsonDerivedTypeAttribute>()
            .Select(shape => shape.DerivedType)
            .OrderBy(t => t.Name);

        Assert.Equal(known, carried);
        Assert.Equal(Enum.GetValues<NotificationType>().Length, OfEveryType.Count());
    }

    [Theory]
    [MemberData(nameof(OfEveryType))]
    public void APayload_ComesBackFromItsRow_AsWhatWasWritten(NotificationType type, NotificationPayload payload)
    {
        var stored = NotificationPayloads.Write(type, payload);

        Assert.Equal(payload, NotificationPayloads.Read(type, stored));
    }

    [Fact]
    public void TheRow_KeepsTheShapesOwnMembers_SpelledAsTheApiSpellsThem_AndNoWordForItsKind()
    {
        // The type column beside it says which shape this is; a second word for it in the text could only disagree.
        Assert.Equal(
            """{"sourceVaultId":1,"targetVaultId":2,"sourceVaultName":"Kasa","targetVaultName":"Vitrin","itemCount":3,"actorName":"Ali Kaya"}""",
            NotificationPayloads.Write(NotificationType.VaultTransferCreated, KasaTransfer)
        );

        // An enum by its name: the bell looks a halt's reason up as notification.halt.IkasConnection.
        Assert.Equal(
            """{"reason":"IkasConnection"}""",
            NotificationPayloads.Write(NotificationType.AutoInvoicingHalted, Halted)
        );
    }

    [Fact]
    public void APayloadOfAnotherTypesShape_IsRefusedWhereItIsSent()
    {
        // Stored, it would be read back as a kasa transfer with every member empty.
        Assert.Throws<ArgumentException>(() =>
            NotificationPayloads.Write(NotificationType.VaultTransferCreated, ProductTransfer)
        );
        Assert.Throws<ArgumentException>(() =>
            NotificationFanout.Rows([7], NotificationType.OrderNotInvoiced, 1, Halted)
        );
    }

    [Theory]
    [MemberData(nameof(OfEveryType))]
    public void OnTheWire_ThePayloadIsAnObject_ThatNamesItsKind(NotificationType type, NotificationPayload payload)
    {
        var notification = new NotificationDto(5, type, 12, payload, IsRead: false, DateTimeOffset.UnixEpoch);

        using var sent = JsonDocument.Parse(JsonSerializer.Serialize(notification, Wire()));
        var body = sent.RootElement.GetProperty("payload");

        // An object, not a string of JSON — and the reader is told which shape it is holding.
        Assert.Equal(JsonValueKind.Object, body.ValueKind);
        var kind = typeof(NotificationPayload)
            .GetCustomAttributes<JsonDerivedTypeAttribute>()
            .Single(shape => shape.DerivedType == payload.GetType())
            .TypeDiscriminator;
        Assert.Equal(kind, body.GetProperty("kind").GetString());
    }

    [Fact]
    public void OnTheWire_EachKindCarriesItsOwnMembers_AndTheLivePushCarriesTheSameObjectTheListDoes()
    {
        var wire = Wire();

        string Sent(NotificationType type, NotificationPayload payload) =>
            JsonDocument
                .Parse(
                    JsonSerializer.Serialize(
                        new NotificationDto(5, type, 12, payload, false, DateTimeOffset.UnixEpoch),
                        wire
                    )
                )
                .RootElement.GetProperty("payload")
                .GetRawText();

        string Pushed(NotificationType type, NotificationPayload payload) =>
            JsonDocument
                .Parse(
                    JsonSerializer.Serialize(
                        new NotificationSseEvent(5, type, 12, payload, DateTimeOffset.UnixEpoch),
                        wire
                    )
                )
                .RootElement.GetProperty("payload")
                .GetRawText();

        Assert.Equal(
            """{"kind":"Transfer","sourceStoreId":3,"targetStoreId":4,"productCount":12,"sourceStoreName":"Merkez","targetStoreName":"Sube","actorName":"Ali Kaya"}""",
            Sent(NotificationType.TransferRequestApproved, ProductTransfer)
        );
        Assert.Equal(
            """{"kind":"InvoiceNotIssued","orderId":"ord-1","saleDocumentId":null,"number":"1042","status":"Failed","errorCode":"1200","reason":"Refused"}""",
            Sent(NotificationType.OrderNotInvoiced, RefusedOrder)
        );
        Assert.Equal(
            """{"kind":"AutoInvoicingHalted","reason":"IkasConnection"}""",
            Sent(NotificationType.AutoInvoicingHalted, Halted)
        );
        // A closure by name: the bell words a partial refund apart from a whole one.
        Assert.Equal(
            """{"kind":"InvoicedOrderClosed","orderId":"ord-1","number":"1042","invoiceNumber":"KGA2026000000001","closure":"PartiallyRefunded"}""",
            Sent(NotificationType.InvoicedOrderClosed, Refunded)
        );
        // A review names the one to open and nothing else — no name, no number, no word for why.
        Assert.Equal(
            """{"kind":"ComplianceReview","matchId":7}""",
            Sent(NotificationType.ComplianceReviewRequested, Review)
        );

        foreach (
            var (type, payload) in OfEveryType.Select(row => ((NotificationType)row[0], (NotificationPayload)row[1]))
        )
            Assert.Equal(Sent(type, payload), Pushed(type, payload));
    }
}

/// <summary>
/// The bell's list and the live push, over real rows: each hands a row's payload back as the shape its type carries,
/// and the two hand back the same one.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class NotificationListTests(SqlServerFixture fixture)
{
    /// <summary>The bus an open tab would hear on.</summary>
    private sealed class RecordingBus : INotificationEventBus
    {
        public List<(int UserId, NotificationSseEvent Event)> Published { get; } = [];

        public ChannelReader<NotificationSseEvent> Subscribe(int userId) => throw new NotSupportedException();

        public void Unsubscribe(int userId, ChannelReader<NotificationSseEvent> reader) =>
            throw new NotSupportedException();

        public void Publish(int userId, NotificationSseEvent evt) => Published.Add((userId, evt));
    }

    [RequiresDockerFact]
    public async Task TheBellsList_AndTheLivePush_HandBackEachRowsPayload_Typed()
    {
        // A tenant of its own, so the rows listed are the ones written here.
        var owner = FakeCurrentUser.ATenant();
        var me = owner.UserId!.Value;
        const int someoneElse = 99;

        var kasaTransfer = new VaultTransferNotificationPayload(1, 2, "Kasa", "Vitrin", 3, "Ayşe Yılmaz");
        var halted = new AutoInvoicingHaltedPayload(AutoIssueHalt.PayFlexAccount);
        var refusedFis = new InvoiceNotIssuedPayload(
            null,
            31,
            "2026-00031",
            InvoiceStatus.Failed,
            "1200",
            "Alıcı hatalı"
        );

        await using var db = fixture.CreateContext(owner);
        List<Notification> rows =
        [
            .. NotificationFanout.Rows([me, someoneElse], NotificationType.VaultTransferCreated, 12, kasaTransfer),
            .. NotificationFanout.Rows([me], NotificationType.AutoInvoicingHalted, 1, halted),
            .. NotificationFanout.Rows([me], NotificationType.OrderNotInvoiced, 31, refusedFis),
        ];
        db.Notifications.AddRange(rows);
        await db.SaveChangesAsync();

        var listed = (
            await new GetNotificationsQueryHandler(db, owner).Handle(
                new GetNotificationsQuery(),
                CancellationToken.None
            )
        ).Value;

        // Mine only, each as the record it was sent as.
        Assert.Equal(3, listed.Count);
        Assert.Equal(kasaTransfer, listed.Single(n => n.Type == NotificationType.VaultTransferCreated).Payload);
        Assert.Equal(halted, listed.Single(n => n.Type == NotificationType.AutoInvoicingHalted).Payload);
        Assert.Equal(refusedFis, listed.Single(n => n.Type == NotificationType.OrderNotInvoiced).Payload);

        // The push that follows the commit carries, for each row, what the list just read for it.
        var bus = new RecordingBus();
        NotificationFanout.Publish(bus, rows);

        Assert.Equal(4, bus.Published.Count);
        foreach (var shown in listed)
        {
            var pushed = bus.Published.Single(p => p.UserId == me && p.Event.NotificationId == shown.Id).Event;
            Assert.Equal(
                (shown.Type, shown.ReferenceId, shown.Payload),
                (pushed.Type, pushed.ReferenceId, pushed.Payload)
            );
        }
    }
}
