using KuyumSmart.Application.Marketplace.Invoicing.Closures;
using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// An ikas order read as the panel's order: its lines filed into columns by the shop's variant mappings, its parcel's
/// state from ikas's statuses, its payment named.
/// </summary>
/// <remarks>
/// <para><b>Columns by variant type, not by position.</b> ikas numbers a product's variants 1, 2, 3 in whatever order
/// the product was set up — chain length is the first on one product and the third on the next. The type's name is
/// the same everywhere, so it decides the column (<see cref="VariantFieldMapping"/>). A type the shop has not mapped,
/// or maps to <see cref="LineField.Ignored"/>, is kept as an extra option: nothing ikas sent is lost.</para>
/// <para><b>The customer's text</b> — what they typed under "Harflerinizi yazınız" — is the personalization, joined to a
/// variant mapped there too (a "Harf" chosen from a list).</para>
/// <para><b>A line ikas cancelled or refunded</b> inside an order that goes on is left out, and the order is where its
/// parcel is — a <c>PARTIALLY_REFUNDED</c> parcel was delivered, and "resend" would copy the pieces the customer kept. An
/// order closed whole — cancelled, or every line of it closed — keeps its lines, so the shop still sees what it was.</para>
/// </remarks>
public static class IkasOrderTranslator
{
    // A partial refund or cancellation is not here: the order goes on with the pieces left, its parcel read as any other.
    private static readonly HashSet<string> Returned = new(StringComparer.Ordinal)
    {
        "REFUNDED",
        "REFUND_REQUESTED",
        "REFUND_REQUEST_ACCEPTED",
        "UNABLE_TO_DELIVER",
    };

    public static ChannelOrder Translate(
        IkasTrackedOrder order,
        IReadOnlyDictionary<string, LineField> fieldByVariantType,
        IReadOnlyDictionary<string, int> catalogIdByProductId
    )
    {
        var status = StatusOf(order);
        var open = order.Lines.Where(l => !OrderClosureRules.IsLineClosed(l.Status)).ToList();
        var lines = status == TrackedOrderStatus.Cancelled || open.Count == 0 ? order.Lines : open;

        return new ChannelOrder(
            order.Id,
            order.OrderNumber,
            order.OrderedAt,
            // ikas keeps a phone as the customer typed it — "+905…", "05…", "5…" — and the panel keeps one form.
            new OrderCustomer(
                order.RecipientName,
                // The panel's own rule, so a foreign web customer's key meets their WhatsApp record; a phone it cannot
                // read is kept as the web shop sent it — a sync never refuses an order over its phone.
                TrackedOrderFormRules.PhoneOf(order.Phone) ?? order.Phone,
                order.City,
                order.District,
                order.AddressLine
            ),
            [.. lines.Select(l => Line(l, fieldByVariantType, catalogIdByProductId))],
            order.ShippingFee,
            order.Total,
            PaymentOf(order.PaymentType),
            order.GiftNote,
            order.CustomerNote,
            order.CustomerOrderCount,
            status,
            new OrderShipment(
                order.Carrier,
                order.TrackingNumber,
                order.TrackingLink,
                order.ShippedAt,
                order.DeliveredAt
            ),
            order.CancelledAt,
            order.UpdatedAt
        );
    }

    /// <summary>
    /// The parcel's state. ikas keeps the order's and the package's statuses apart and not always consistent (a
    /// cash-on-delivery order cancelled before delivery keeps no <c>cancelledAt</c>), so both are read — and the lines:
    /// ikas cancelling or refunding every line one by one leaves the order <c>CREATED</c> (OrderClosureRules).
    /// </summary>
    public static TrackedOrderStatus StatusOf(IkasTrackedOrder order)
    {
        var package = order.PackageStatus ?? string.Empty;
        var everyLineClosed = order.Lines.Count > 0 && order.Lines.All(l => OrderClosureRules.IsLineClosed(l.Status));
        if (
            Returned.Contains(package)
            || order.Status == "REFUNDED"
            || (everyLineClosed && order.Lines.Any(l => l.Status == "REFUNDED"))
        )
            return TrackedOrderStatus.Returned;
        if (
            order.Status == "CANCELLED"
            || order.CancelledAt is not null
            || everyLineClosed
            || package is "CANCELLED" or "CANCEL_REQUESTED"
        )
            return TrackedOrderStatus.Cancelled;
        if (order.DeliveredAt is not null || package is "DELIVERED" or "PARTIALLY_DELIVERED")
            return TrackedOrderStatus.Delivered;
        if (package is "FULFILLED" or "PARTIALLY_FULFILLED" || order.TrackingNumber is not null)
            return TrackedOrderStatus.Shipped;
        return TrackedOrderStatus.Open;
    }

    /// <summary>ikas's payment method types, as the shop's.</summary>
    public static OrderPaymentMethod? PaymentOf(string? type) =>
        type switch
        {
            null => null,
            "CASH_ON_DELIVERY" => OrderPaymentMethod.CashOnDelivery,
            "CREDIT_CARD_ON_DELIVERY" => OrderPaymentMethod.CardOnDelivery,
            "CREDIT_CARD" => OrderPaymentMethod.CreditCard,
            "MONEY_ORDER" => OrderPaymentMethod.BankTransfer,
            _ => OrderPaymentMethod.Other,
        };

    private static OrderLineDraft Line(
        IkasTrackedLine line,
        IReadOnlyDictionary<string, LineField> fieldByVariantType,
        IReadOnlyDictionary<string, int> catalogIdByProductId
    )
    {
        var fields = new Dictionary<LineField, List<string>>();
        var extras = new List<LineOption>();

        foreach (var value in line.VariantValues)
        {
            var field = fieldByVariantType.GetValueOrDefault(value.TypeName, LineField.Ignored);
            if (field == LineField.Ignored)
                extras.Add(new LineOption { Name = value.TypeName, Value = value.ValueName });
            else
                Add(fields, field, value.ValueName);
        }

        foreach (var text in line.TextOptions)
            Add(fields, LineField.Personalization, text.Value);

        return new OrderLineDraft(
            line.ProductId is { } productId && catalogIdByProductId.TryGetValue(productId, out var catalogId)
                ? catalogId
                : null,
            line.ProductId,
            line.Name,
            line.MainImageId,
            line.Quantity,
            line.UnitPrice,
            new LineAttributes(
                Personalization: Joined(fields, LineField.Personalization, " "),
                Figure: Joined(fields, LineField.Figure),
                ChainType: Joined(fields, LineField.ChainType),
                Size: Joined(fields, LineField.Size),
                Plating: Joined(fields, LineField.Plating),
                StoneStyle: Joined(fields, LineField.StoneStyle),
                DesignTemplate: Joined(fields, LineField.DesignTemplate)
            ),
            ExternalLineId: line.Id,
            ExtraOptions: extras
        );
    }

    private static void Add(Dictionary<LineField, List<string>> fields, LineField field, string value)
    {
        if (!fields.TryGetValue(field, out var values))
            fields[field] = values = [];
        values.Add(value);
    }

    private static string? Joined(
        Dictionary<LineField, List<string>> fields,
        LineField field,
        string separator = ", "
    ) => fields.TryGetValue(field, out var values) ? string.Join(separator, values) : null;
}
