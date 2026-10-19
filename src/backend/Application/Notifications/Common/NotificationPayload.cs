using System.Text.Json;
using System.Text.Json.Serialization;
using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;
using KuyumSmart.Application.Transfers.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.Common;

/// <summary>What a notification carries beyond its type and the record it is about — one shape for each kind of news.</summary>
/// <remarks>
/// <para><b>Typed on the wire, so the contract says it.</b> It used to travel as a string of JSON, which the OpenAPI
/// document could only call "a string": the bell declared the members again by hand, every one optional, and parsed
/// behind a try/catch. As a closed set of shapes the document describes each, the client's types are generated, and a
/// member renamed here fails the client's build instead of drawing an empty row.</para>
///
/// <para><b><c>kind</c> names the shape, and is the reader's to switch on.</b> A notification's <c>type</c> says what
/// happened — three types share the product transfer's shape, three the kasa transfer's — while <c>kind</c> says
/// which members are there. The shapes are listed here because the serializer has to be told the whole set
/// (<see cref="JsonDerivedTypeAttribute"/>); a new one is added to this list and to <see cref="NotificationPayloads"/>,
/// and a test fails until it is in both.</para>
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(TransferNotificationPayload), "Transfer")]
[JsonDerivedType(typeof(VaultTransferNotificationPayload), "VaultTransfer")]
[JsonDerivedType(typeof(InvoiceNotIssuedPayload), "InvoiceNotIssued")]
[JsonDerivedType(typeof(AutoInvoicingHaltedPayload), "AutoInvoicingHalted")]
[JsonDerivedType(typeof(ComplianceReviewPayload), "ComplianceReview")]
[JsonDerivedType(typeof(ComplianceListUnavailablePayload), "ComplianceListUnavailable")]
[JsonDerivedType(typeof(InvoicedOrderClosedPayload), "InvoicedOrderClosed")]
public abstract record NotificationPayload;

/// <summary>
/// A notification's payload as its row keeps it: written when the news is told, read back for the bell and for the
/// live push.
/// </summary>
/// <remarks>
/// <para><b>The row's type says which shape its payload is.</b> The column holds that shape's own members as JSON and
/// nothing naming it — the type beside it already does, and a second word for the same thing in the text would be one
/// that could disagree with the column. So a payload is written as what it is and read as what its type says, and
/// <c>kind</c> exists only on the wire (<see cref="NotificationPayload"/>).</para>
///
/// <para><b>One reader</b>, for the list the bell opens with and for every push after it: the two hand the client the
/// same object for the same row because they are the same call.</para>
/// </remarks>
public static class NotificationPayloads
{
    /// <summary>
    /// The stored spelling: camelCase, and an enum by its name — the API's own wire rule (<c>JsonExtensions</c>), kept
    /// in the column too so a row reads the same in the database as it does in the browser.
    /// </summary>
    private static readonly JsonSerializerOptions Stored = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The shape a notification of <paramref name="type"/> carries.</summary>
    public static Type ShapeOf(NotificationType type) =>
        type switch
        {
            NotificationType.TransferRequestCreated
            or NotificationType.TransferRequestApproved
            or NotificationType.TransferRequestRejected => typeof(TransferNotificationPayload),
            NotificationType.VaultTransferCreated
            or NotificationType.VaultTransferApproved
            or NotificationType.VaultTransferRejected
            or NotificationType.VaultTransferCancelled => typeof(VaultTransferNotificationPayload),
            NotificationType.OrderNotInvoiced => typeof(InvoiceNotIssuedPayload),
            NotificationType.AutoInvoicingHalted => typeof(AutoInvoicingHaltedPayload),
            NotificationType.ComplianceReviewRequested => typeof(ComplianceReviewPayload),
            NotificationType.ComplianceListUnavailable => typeof(ComplianceListUnavailablePayload),
            NotificationType.InvoicedOrderClosed => typeof(InvoicedOrderClosedPayload),
            _ => throw new ArgumentOutOfRangeException(
                nameof(type),
                type,
                "A notification type with no payload shape."
            ),
        };

    /// <summary>The payload as the row keeps it.</summary>
    /// <exception cref="ArgumentException">
    /// The payload is not the shape <paramref name="type"/> carries. A sender's mistake, caught where it is made: stored,
    /// the row would be read back as its type's shape and come out with every member empty.
    /// </exception>
    public static string Write(NotificationType type, NotificationPayload payload)
    {
        var shape = ShapeOf(type);
        if (payload.GetType() != shape)
            throw new ArgumentException(
                $"A {type} notification carries a {shape.Name}, not a {payload.GetType().Name}.",
                nameof(payload)
            );

        return JsonSerializer.Serialize(payload, shape, Stored);
    }

    /// <summary>The payload a row of <paramref name="type"/> keeps, as the shape that type carries.</summary>
    public static NotificationPayload Read(NotificationType type, string stored) =>
        (NotificationPayload)JsonSerializer.Deserialize(stored, ShapeOf(type), Stored)!;
}
