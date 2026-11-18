using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A WhatsApp customer is a record: the same phone and folded name as an order's key, and the last address the tenant
/// sent to — never one older than the address it already holds.
/// </summary>
public class WhatsAppCustomerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 24, 10, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Order(DateTimeOffset orderedAt, string address) =>
        TrackedOrder
            .Enter(
                1,
                orderedAt,
                new OrderCustomer("Ahmet Örnek", "+905321112233", "İstanbul", "Avcılar", address),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1000m, new LineAttributes("A Ö"))],
                1,
                Now
            )
            .Value;

    [Fact]
    public void Create_KeysTheCustomer_LikeAnOrder()
    {
        var customer = WhatsAppCustomer.Create("Ahmet  ÖRNEK", "+905321112233");

        Assert.Equal(TrackedOrder.KeyOf("Ahmet Örnek", "+905321112233"), customer.Key);
        Assert.Equal("Ahmet  ÖRNEK", customer.Name);
    }

    [Fact]
    public void Rename_ReKeys()
    {
        var customer = WhatsAppCustomer.Create("Ahmet Örnek", "+905321112233");

        customer.Rename("Mehmet", "+905330000000");

        Assert.Equal(TrackedOrder.KeyOf("Mehmet", "+905330000000"), customer.Key);
        Assert.Equal(("Mehmet", "+905330000000"), (customer.Name, customer.Phone));
    }

    [Fact]
    public void TakeAddressOf_TakesTheFirstAndALaterOrdersAddress()
    {
        var customer = WhatsAppCustomer.Create("Ahmet Örnek", "+905321112233");

        Assert.True(customer.TakeAddressOf(Order(Now, "Eski kapı")));
        Assert.True(customer.TakeAddressOf(Order(Now.AddDays(1), "Yeni kapı")));

        Assert.Equal("Yeni kapı", customer.AddressLine);
        Assert.Equal(Now.AddDays(1), customer.AddressAt);
    }

    /// <summary>An order typed today from last week's chat holds last week's address.</summary>
    [Fact]
    public void TakeAddressOf_KeepsANewerAddress()
    {
        var customer = WhatsAppCustomer.Create("Ahmet Örnek", "+905321112233");
        customer.TakeAddressOf(Order(Now, "Yeni kapı"));

        Assert.False(customer.TakeAddressOf(Order(Now.AddDays(-7), "Eski kapı")));

        Assert.Equal("Yeni kapı", customer.AddressLine);
    }

    [Fact]
    public void SetAddress_IsTheNewest()
    {
        var customer = WhatsAppCustomer.Create("Ahmet Örnek", "+905321112233");

        customer.SetAddress("Kocaeli", "Derince", "Dialogdan", Now);

        Assert.False(customer.TakeAddressOf(Order(Now.AddHours(-1), "Eski kapı")));
        Assert.Equal(("Kocaeli", "Derince", "Dialogdan"), (customer.City, customer.District, customer.AddressLine));
    }

    [Fact]
    public void CanDelete_OnlyACancelledWhatsAppOrder()
    {
        var open = Order(Now, "Kapı");
        Assert.Equal(OrderTrackingErrors.NotCancelled, open.CanDelete().Error);

        open.Cancel(Now, TestChoices.Reason());
        Assert.True(open.CanDelete().IsSuccess);

        var web = TrackedOrder.Import(
            2,
            new ChannelOrder(
                "o-1",
                "1001",
                Now,
                new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
                [new OrderLineDraft(null, "p-1", "Kolye", null, 1, 1000m, new LineAttributes(), ExternalLineId: "l-1")],
                0m,
                1000m,
                OrderPaymentMethod.CardOnDelivery,
                null,
                null,
                1,
                TrackedOrderStatus.Cancelled,
                new OrderShipment(null, null, null, null, null),
                Now,
                null
            ),
            Now
        );
        Assert.Equal(OrderTrackingErrors.ChannelOwned, web.CanDelete().Error);
    }
}
