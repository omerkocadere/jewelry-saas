using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Two owners, never crossing: the web shop rewrites what it owns and keeps the shop's own decisions; the shop edits only
/// what it owns on a web order.
/// </summary>
public class TrackedOrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 15, 9, 0, 0, TimeSpan.Zero);

    private static OrderLineDraft Draft(string lineId, string personalization = "N K C", string size = "50 cm") =>
        new(
            7,
            "p-1",
            "Aile Kolyesi ( 3 harfli )",
            "img-1",
            1,
            1859m,
            new LineAttributes(Personalization: personalization, Size: size),
            ExternalLineId: lineId
        );

    private static ChannelOrder Channel(
        TrackedOrderStatus status = TrackedOrderStatus.Open,
        string? tracking = null,
        OrderLineDraft[]? lines = null
    ) =>
        new(
            "o-1",
            "1001",
            Now.AddDays(-2),
            new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
            lines is { Length: > 0 } ? lines : [Draft("l-1")],
            0m,
            1859m,
            OrderPaymentMethod.CardOnDelivery,
            null,
            null,
            1,
            status,
            new OrderShipment(tracking is null ? null : "DHL eCommerce", tracking, null, null, null),
            null
        );

    /// <summary>A web order as the panel holds it, with its lines given database ids.</summary>
    private static TrackedOrder Imported()
    {
        var order = TrackedOrder.Import(1, Channel(), Now);
        var id = 1;
        foreach (var line in order.Lines)
            line.Id = id++;
        return order;
    }

    [Fact]
    public void AWebOrderUnchanged_IsNotRewritten()
    {
        var order = Imported();

        Assert.False(order.ApplyChannel(Channel(), Now));
        Assert.Single(order.Events);
    }

    /// <summary>The web shop's change never takes away what the shop decided: the stage, the punta mark, urgency, its note.</summary>
    [Fact]
    public void TheWebShopsChange_KeepsTheShopsDecisions()
    {
        var order = Imported();
        var line = Assert.Single(order.Lines);
        order.SetLineStage(line.Id, 4, "P18", Now);
        order.EditTerms(
            new OrderTerms(OrderKind.NewSale, new DateOnly(2026, 10, 20), true, "Kargo öncesi görsel atılacak", null),
            Now
        );

        var changed = order.ApplyChannel(
            Channel(TrackedOrderStatus.Shipped, "815962074690", [Draft("l-1", size: "60 cm")]),
            Now
        );

        Assert.True(changed);
        Assert.Equal(TrackedOrderStatus.Shipped, order.Status);
        Assert.Equal("815962074690", order.TrackingNumber);
        Assert.Equal("60 cm", line.Size);
        Assert.Equal(4, line.ProductionStageId);
        Assert.True(order.IsUrgent);
        Assert.Equal(new DateOnly(2026, 10, 20), order.SpecialShipDate);
        Assert.Equal("Kargo öncesi görsel atılacak", order.Note);
    }

    [Fact]
    public void ALineTheWebShopRemoved_LeavesTheOrder()
    {
        var order = Imported();

        order.ApplyChannel(Channel(lines: [Draft("l-2", "A B")]), Now);

        Assert.Equal(["l-2"], order.Lines.Select(l => l.ExternalLineId));
    }

    [Fact]
    public void AWebOrdersCustomerAndPieces_AreTheWebShops()
    {
        var order = Imported();

        var edited = order.EditManual(
            new OrderCustomer("Başkası", "05000000000", "Ankara", "Çankaya", "x"),
            new OrderTerms(OrderKind.NewSale, null, false, null, null),
            null,
            0m,
            null,
            [Draft("l-1")],
            [1],
            Now
        );

        Assert.Equal(OrderTrackingErrors.ChannelOwned, edited.Error);
        Assert.Equal(OrderTrackingErrors.ChannelOwned, order.Cancel(Now).Error);
    }

    /// <summary>
    /// The order keeps a key per place it is looked up by — customer, phone, numbers — and each piece one for what is
    /// written on it. The product's name is in none — "Altın Kaplama" is on nearly every piece.
    /// </summary>
    [Fact]
    public void AnOrderIsFound_ByItsLettersAndItsCustomer()
    {
        var order = TrackedOrder.Enter(
            12,
            OrderChannel.WhatsApp,
            Now,
            // Stored as the handlers store it, E.164 (AddressParser.NormalizePhone).
            new OrderCustomer("Ozan Unutkan", "+905321112233", "İstanbul", "Avcılar", "Merkez mah."),
            new OrderTerms(OrderKind.NewSale, null, false, null, null),
            OrderPaymentMethod.BankTransfer,
            60m,
            null,
            [Draft("x", "N, K, C 6 numara kalp")],
            1,
            Now
        );

        var line = Assert.Single(order.Lines);
        Assert.Equal("nkc6numarakalp", line.SearchKey);
        Assert.Equal("ozanunutkan", order.CustomerSearchKey);
        Assert.Equal("905321112233|05321112233", order.PhoneSearchKey);
        Assert.Equal("12", order.NumberSearchKey);
        Assert.DoesNotContain(
            OrderSearchText.Compact("Aile Kolyesi"),
            string.Join('|', order.CustomerSearchKey, order.PhoneSearchKey, order.NumberSearchKey, line.SearchKey)
        );
        Assert.Equal(1859m + 60m, order.Total);
    }

    /// <summary>An edit keeps each line's production stage when it names the line it replaces.</summary>
    [Fact]
    public void EditingATypedOrder_KeepsTheStagesOfTheLinesItKeeps()
    {
        var order = TrackedOrder.Enter(
            12,
            OrderChannel.WhatsApp,
            Now,
            new OrderCustomer("Ayşe", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
            new OrderTerms(OrderKind.NewSale, null, false, null, null),
            null,
            0m,
            null,
            [Draft("a"), Draft("b")],
            1,
            Now
        );
        var first = order.Lines.First();
        first.Id = 1;
        order.Lines.Last().Id = 2;
        order.SetLineStage(1, 4, "Sevke hazır", Now);

        var edited = order.EditManual(
            new OrderCustomer("Ayşe", "05321112233", "İstanbul", "Avcılar", "Yeni adres"),
            new OrderTerms(OrderKind.NewSale, null, false, null, null),
            null,
            0m,
            null,
            [Draft("a", "A B nazar")],
            [1],
            Now
        );

        Assert.True(edited.IsSuccess);
        var kept = Assert.Single(order.Lines);
        Assert.Same(first, kept);
        Assert.Equal(4, kept.ProductionStageId);
        Assert.Equal("A B nazar", kept.Personalization);
        Assert.Equal("abnazar", kept.SearchKey);
        Assert.Equal("Yeni adres", order.AddressLine);
    }

    /// <summary>A customer's note longer than its column is clipped, never a failed sync.</summary>
    [Fact]
    public void TextLongerThanItsColumn_IsClipped()
    {
        var long_ = new string('x', TrackedOrder.NoteMaxLength + 50);
        var order = TrackedOrder.Import(1, Channel() with { CustomerNote = long_ }, Now);

        Assert.Equal(TrackedOrder.NoteMaxLength, order.CustomerNote!.Length);
    }
}
