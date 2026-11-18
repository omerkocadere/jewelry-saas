using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// An ikas order read as the panel's: its variant values filed by type name — chain length is the first variant of one
/// product and the third of the next — the customer's text as the personalization, nothing ikas sent lost.
/// </summary>
public class IkasOrderTranslatorTests
{
    private static readonly Dictionary<string, LineField> Fields = new(StringComparer.Ordinal)
    {
        ["Zincir Uzunluğu"] = LineField.Size,
        ["Zincir Çeşidi"] = LineField.ChainType,
        ["Figür Çeşitleri"] = LineField.Figure,
        ["1. CHARM"] = LineField.Figure,
        ["2. CHARM"] = LineField.Figure,
        ["Tasarım Şablonu"] = LineField.Ignored,
    };

    private static IkasTrackedLine Line(string id, string? status = null, params IkasVariantValue[] values) =>
        new(
            id,
            status,
            "p-1",
            "Baş Harf Eş Kolyesi",
            "img-1",
            1,
            1299m,
            values,
            [new IkasTextOption("harflerinizi yazınız", "K İ")]
        );

    private static IkasTrackedOrder Order(
        string? status = "CREATED",
        string? packageStatus = "READY_FOR_SHIPMENT",
        string? paymentType = "CASH_ON_DELIVERY",
        string? tracking = null,
        DateTimeOffset? deliveredAt = null,
        IkasTrackedLine[]? lines = null
    ) =>
        new(
            "o-1",
            "1001",
            new DateTimeOffset(2026, 10, 7, 21, 0, 0, TimeSpan.Zero),
            UpdatedAt: null,
            status,
            packageStatus,
            CancelledAt: null,
            deliveredAt,
            CustomerOrderCount: 2,
            "Pınar Deniz",
            "+905530130182",
            "İstanbul",
            "Silivri",
            "Gül sk. 3",
            paymentType,
            ShippingFee: 60m,
            Total: 1359m,
            GiftNote: "İyi ki varsın",
            CustomerNote: null,
            tracking is null ? null : "DHL eCommerce",
            tracking,
            TrackingLink: null,
            ShippedAt: null,
            lines is { Length: > 0 }
                ? lines
                :
                [
                    Line(
                        "l-1",
                        null,
                        new IkasVariantValue("Figür Çeşitleri", "Boş Kalp"),
                        new IkasVariantValue("Zincir Uzunluğu", "70 cm"),
                        new IkasVariantValue("Zincir Çeşidi", "Singapur ( KALIN ) Zincir"),
                        new IkasVariantValue("Tasarım Şablonu", "1 Numaralı")
                    ),
                ]
        );

    private static ChannelOrder Translate(IkasTrackedOrder order) =>
        IkasOrderTranslator.Translate(order, Fields, new Dictionary<string, int> { ["p-1"] = 7 });

    private static IEnumerable<LineChoice> ChoicesOf(OrderLineDraft line, LineField field) =>
        line.Attributes.Choices!.Where(c => c.Field == field);

    private static IEnumerable<string> ValuesOf(OrderLineDraft line, LineField field) =>
        ChoicesOf(line, field).Select(c => c.Value);

    /// <summary>
    /// A necklace sold with a first and a second charm: both are figures, each kept under its own option — never joined
    /// into one "NAZAR, KALP" that no list holds and no filter finds. Every value is one choice, in the order ikas sent
    /// them, and an option nobody filed is kept too, in no column.
    /// </summary>
    [Fact]
    public void TwoCharms_AreTwoChoices_NothingJoined()
    {
        var order = Order(
            lines:
            [
                Line(
                    "l-1",
                    null,
                    new IkasVariantValue("1. CHARM", "NAZAR"),
                    new IkasVariantValue("2. CHARM", "KALP"),
                    new IkasVariantValue("Zincir Çeşidi", "Forse"),
                    new IkasVariantValue("Hediye paketi", "Kutulu")
                ),
            ]
        );

        var line = Assert.Single(Translate(order).Lines);

        Assert.Equal(
            [
                new LineChoice(LineField.Figure, "1. CHARM", "NAZAR"),
                new LineChoice(LineField.Figure, "2. CHARM", "KALP"),
                new LineChoice(LineField.ChainType, "Zincir Çeşidi", "Forse"),
                new LineChoice(LineField.Ignored, "Hediye paketi", "Kutulu"),
            ],
            line.Attributes.Choices
        );
    }

    [Fact]
    public void VariantValues_AreFiledByTheirTypeName()
    {
        var line = Assert.Single(Translate(Order()).Lines);

        Assert.Equal(
            [new LineChoice(LineField.Figure, "Figür Çeşitleri", "Boş Kalp")],
            ChoicesOf(line, LineField.Figure)
        );
        Assert.Equal(["70 cm"], ValuesOf(line, LineField.Size));
        Assert.Equal(["Singapur ( KALIN ) Zincir"], ValuesOf(line, LineField.ChainType));
        Assert.Equal(7, line.CatalogProductId);
        Assert.Equal("l-1", line.ExternalLineId);
    }

    [Fact]
    public void TheCustomersText_IsThePersonalization() =>
        Assert.Equal("K İ", Assert.Single(Translate(Order()).Lines).Attributes.Personalization);

    /// <summary>A type mapped nowhere, or ignored, is kept on the line — never dropped.</summary>
    [Fact]
    public void AnIgnoredType_IsKeptAsAnExtraOption()
    {
        var option = Assert.Single(ChoicesOf(Assert.Single(Translate(Order()).Lines), LineField.Ignored));

        Assert.Equal("Tasarım Şablonu", option.Option);
        Assert.Equal("1 Numaralı", option.Value);
    }

    [Fact]
    public void ALineCancelledInsideAnOrderThatGoesOn_IsLeftOut()
    {
        var order = Order(lines: [Line("l-1"), Line("l-2", "CANCELLED")]);

        Assert.Equal(["l-1"], Translate(order).Lines.Select(l => l.ExternalLineId));
    }

    [Fact]
    public void AnOrderCancelledWhole_KeepsItsLines()
    {
        var order = Order(status: "CANCELLED", packageStatus: "CANCELLED", lines: [Line("l-1", "CANCELLED")]);

        var translated = Translate(order);
        Assert.Equal(TrackedOrderStatus.Cancelled, translated.Status);
        Assert.Single(translated.Lines);
    }

    /// <summary>ikas cancels the lines one by one and leaves the order CREATED: the order is cancelled, and keeps them.</summary>
    [Fact]
    public void AnOrderWhoseEveryLineIsCancelled_IsCancelled_AndKeepsItsLines()
    {
        var translated = Translate(Order(lines: [Line("l-1", "CANCELLED"), Line("l-2", "CANCELLED")]));

        Assert.Equal(TrackedOrderStatus.Cancelled, translated.Status);
        Assert.Equal(["l-1", "l-2"], translated.Lines.Select(l => l.ExternalLineId));
    }

    /// <summary>A refund of the whole order: it came back, and the tenant still sees what came back.</summary>
    [Fact]
    public void AnOrderRefundedWhole_IsReturned_AndKeepsItsLines()
    {
        var translated = Translate(
            Order(status: "REFUNDED", packageStatus: "REFUNDED", lines: [Line("l-1", "REFUNDED")])
        );

        Assert.Equal(TrackedOrderStatus.Returned, translated.Status);
        Assert.Equal(["l-1"], translated.Lines.Select(l => l.ExternalLineId));
    }

    /// <summary>
    /// One piece of two refunded after delivery: the order was delivered and goes on with the piece kept — not a return
    /// whose "resend" would copy the piece the customer kept.
    /// </summary>
    [Fact]
    public void APartialRefund_LeavesTheOrderWhereItsParcelIs_WithThePieceKept()
    {
        var translated = Translate(
            Order(
                status: "PARTIALLY_REFUNDED",
                packageStatus: "PARTIALLY_REFUNDED",
                tracking: "815962074690",
                deliveredAt: new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero),
                lines: [Line("l-1", "REFUNDED"), Line("l-2", "DELIVERED")]
            )
        );

        Assert.Equal(TrackedOrderStatus.Delivered, translated.Status);
        Assert.Equal(["l-2"], translated.Lines.Select(l => l.ExternalLineId));
    }

    /// <summary>One piece of two cancelled before it left: the other is still to be made.</summary>
    [Fact]
    public void APartialCancel_LeavesTheOrderOpen_WithThePieceLeft()
    {
        var translated = Translate(
            Order(packageStatus: "PARTIALLY_CANCELLED", lines: [Line("l-1", "CANCELLED"), Line("l-2")])
        );

        Assert.Equal(TrackedOrderStatus.Open, translated.Status);
        Assert.Equal(["l-2"], translated.Lines.Select(l => l.ExternalLineId));
    }

    [Theory]
    [InlineData("CREATED", "READY_FOR_SHIPMENT", null, TrackedOrderStatus.Open)]
    [InlineData("CREATED", "UNFULFILLED", null, TrackedOrderStatus.Open)]
    [InlineData("CREATED", "FULFILLED", "815962074690", TrackedOrderStatus.Shipped)]
    [InlineData("CREATED", "READY_FOR_SHIPMENT", "815962074690", TrackedOrderStatus.Shipped)]
    [InlineData("CREATED", "DELIVERED", "815962074690", TrackedOrderStatus.Delivered)]
    [InlineData("CANCELLED", "CANCELLED", null, TrackedOrderStatus.Cancelled)]
    [InlineData("REFUNDED", "REFUNDED", null, TrackedOrderStatus.Returned)]
    [InlineData("CREATED", "UNABLE_TO_DELIVER", "815962074690", TrackedOrderStatus.Returned)]
    public void TheParcelsState_IsReadFromBothStatuses(
        string status,
        string packageStatus,
        string? tracking,
        TrackedOrderStatus expected
    ) => Assert.Equal(expected, Translate(Order(status, packageStatus, tracking: tracking)).Status);

    [Theory]
    [InlineData("CASH_ON_DELIVERY", OrderPaymentMethod.CashOnDelivery)]
    [InlineData("CREDIT_CARD_ON_DELIVERY", OrderPaymentMethod.CardOnDelivery)]
    [InlineData("CREDIT_CARD", OrderPaymentMethod.CreditCard)]
    [InlineData("MONEY_ORDER", OrderPaymentMethod.BankTransfer)]
    [InlineData("SOMETHING_NEW", OrderPaymentMethod.Other)]
    public void PaymentTypes_AreTheTenants(string type, OrderPaymentMethod method) =>
        Assert.Equal(method, Translate(Order(paymentType: type)).PaymentMethod);
}
