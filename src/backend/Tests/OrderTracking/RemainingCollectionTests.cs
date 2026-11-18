using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "Kalan tahsilat": what DHL collects at the door of a WhatsApp order. A bank-transfer order holds it — nothing when the
/// whole amount came, the rest when a part did — and no other order does; what the door expects of any order is
/// <see cref="TrackedOrder.ExpectedDoorAmount"/>.
/// </summary>
public class RemainingCollectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A WhatsApp order of one piece, 1.500 in all.</summary>
    private static TrackedOrder Typed(OrderPaymentMethod? method, decimal? remaining = null) =>
        TrackedOrder
            .Enter(
                1,
                Now,
                new OrderCustomer("omer", "+905321234567", "Adana", "Aladağ", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                method,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1500m, new LineAttributes("O"))],
                0,
                Now,
                remainingCollection: remaining
            )
            .Value;

    /// <summary>A web order, paid by bank transfer in the web shop.</summary>
    private static TrackedOrder Web(OrderPaymentMethod method) =>
        TrackedOrder.Import(
            2,
            new ChannelOrder(
                "ikas-2",
                "4002",
                Now.AddDays(-1),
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
                0m,
                1000m,
                method,
                null,
                null,
                1,
                TrackedOrderStatus.Open,
                new OrderShipment(null, null, null, null, null),
                null,
                Now
            ),
            Now
        );

    [Fact]
    public void ABankTransferOrder_StartsWithNothingLeftToCollect()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer);

        Assert.Equal(0m, order.RemainingCollection);
        Assert.Equal(0m, order.ExpectedDoorAmount());
    }

    [Fact]
    public void APartTransfer_LeavesTheRemainderToCollect()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer);

        var set = order.SetRemainingCollection(750m, Now);

        Assert.True(set.IsSuccess);
        Assert.Equal(750m, order.ExpectedDoorAmount());
        Assert.Single(order.Events, e => e.Kind == TrackedOrderEventKind.Edited);
    }

    [Fact]
    public void ARemainderTypedWithTheOrder_IsKept()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer, 400m);

        Assert.Equal(400m, order.RemainingCollection);
    }

    [Theory]
    [InlineData(OrderPaymentMethod.CashOnDelivery)]
    [InlineData(OrderPaymentMethod.CardOnDelivery)]
    public void CashOrCardAtTheDoor_ExpectsTheWholeTotal(OrderPaymentMethod method)
    {
        var order = Typed(method);

        Assert.Equal(order.Total, order.ExpectedDoorAmount());
        Assert.Null(order.RemainingCollection);
    }

    [Fact]
    public void ACardPaidAhead_ExpectsNothing()
    {
        Assert.Equal(0m, Typed(OrderPaymentMethod.CreditCard).ExpectedDoorAmount());
        Assert.Null(Typed(OrderPaymentMethod.Other).ExpectedDoorAmount());
        Assert.Null(Typed(null).ExpectedDoorAmount());
    }

    /// <summary>
    /// The Kargolar list asks the database what an order expects at the door (<c>HasDoorGap</c>), so the rule is written
    /// twice: as <see cref="TrackedOrder.ExpectedDoorAmount"/> and as an expression a query can run. They must read every
    /// payment method — one a new enum value adds included — alike.
    /// </summary>
    [Fact]
    public void TheQueryFormOfTheDoorAmount_ReadsEveryPaymentMethodAsTheOrderDoes()
    {
        var inAQuery = TrackedOrder.ExpectedDoorAmountExpression.Compile();
        TrackedOrder[] orders =
        [
            .. Enum.GetValues<OrderPaymentMethod>().Select(method => Typed(method)),
            Typed(null),
            Typed(OrderPaymentMethod.BankTransfer, 750m),
            Web(OrderPaymentMethod.BankTransfer),
            Web(OrderPaymentMethod.CashOnDelivery),
        ];

        Assert.All(orders, order => Assert.Equal(order.ExpectedDoorAmount(), inAQuery(order)));
    }

    [Fact]
    public void LeavingBankTransfer_ClearsTheRemainder()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer, 400m);

        var changed = order.ChangePayment(OrderPaymentMethod.CashOnDelivery, null, Now);

        Assert.True(changed.IsSuccess);
        Assert.Null(order.RemainingCollection);
    }

    [Fact]
    public void SwitchingToBankTransfer_StoresZero_AndAKeptRemainderSurvivesAStatusChange()
    {
        var order = Typed(OrderPaymentMethod.CashOnDelivery);

        order.ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Awaiting, Now);
        Assert.Equal(0m, order.RemainingCollection);

        order.SetRemainingCollection(500m, Now);
        order.ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Received, Now);
        Assert.Equal(500m, order.RemainingCollection);
    }

    [Fact]
    public void ARemainderAboveTheTotal_IsRefused()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer);

        var set = order.SetRemainingCollection(order.Total + 1, Now);

        Assert.Equal(OrderTrackingErrors.RemainingAboveTotal, set.Error);
        Assert.Equal(0m, order.RemainingCollection);
    }

    [Fact]
    public void ANegativeRemainder_IsRefused_EverywhereItIsSet()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer, 400m);

        Assert.Equal(OrderTrackingErrors.RemainingBelowZero, order.SetRemainingCollection(-1m, Now).Error);
        Assert.Equal(
            OrderTrackingErrors.RemainingBelowZero,
            order.ChangePayment(OrderPaymentMethod.BankTransfer, null, Now, -0.01m).Error
        );

        var entered = TrackedOrder.Enter(
            3,
            Now,
            new OrderCustomer("omer", "+905321234567", "Adana", "Aladağ", "Merkez mah."),
            new OrderTerms(null, false, null, null),
            OrderPaymentMethod.BankTransfer,
            0m,
            null,
            [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1500m, new LineAttributes("O"))],
            0,
            Now,
            remainingCollection: -5m
        );
        Assert.Equal(OrderTrackingErrors.RemainingBelowZero, entered.Error);
    }

    [Fact]
    public void ARemainderEqualToTheTotal_IsKept()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer);

        Assert.True(order.SetRemainingCollection(order.Total, Now).IsSuccess);
        Assert.Equal(order.Total, order.RemainingCollection);
    }

    /// <summary>The step names the remainder when it changes — to a part, and back to nothing — and not when it does not.</summary>
    [Fact]
    public void TheRemainingPart_IsNamedWhenItChanges_From750To0_AndNotWhenItDoesNot()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer);
        order.SetRemainingCollection(750m, Now);
        Assert.Equal("Remaining", order.Events.Last().Detail);
        var steps = order.Events.Count;

        order.SetRemainingCollection(0m, Now);
        Assert.Equal(steps + 1, order.Events.Count);
        Assert.Equal(TrackedOrderEventKind.Edited, order.Events.Last().Kind);
        Assert.Equal("Remaining", order.Events.Last().Detail);
        Assert.Equal(0m, order.RemainingCollection);

        order.SetRemainingCollection(0m, Now);
        Assert.Equal(steps + 1, order.Events.Count);
    }

    private static KuyumSmart.Domain.Common.Result EditTo(TrackedOrder order, decimal price, decimal? remaining) =>
        order.Edit(
            order.Recipient(),
            new OrderTerms(null, false, null, null),
            OrderPaymentMethod.BankTransfer,
            0m,
            null,
            [new OrderLineDraft(null, null, "Harf Kolye", null, 1, price, new LineAttributes("O"))],
            [null],
            Now,
            null,
            null,
            null,
            markUpdated: false,
            remainingCollection: remaining
        );

    /// <summary>
    /// A price cut that leaves the kept remainder above the new total, with no amount sent (the form hides the box when
    /// DHL's export is off), brings the remainder down to the total: the whole of it is left for the door.
    /// </summary>
    [Fact]
    public void AnEditLoweringTheTotalBelowTheKeptRemainder_ClampsItToTheTotal()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer, 750m);

        var edited = EditTo(order, 500m, null);

        Assert.True(edited.IsSuccess);
        Assert.Equal(500m, order.Total);
        Assert.Equal(500m, order.RemainingCollection);
        Assert.Equal(500m, order.ExpectedDoorAmount());
    }

    /// <summary>An amount the request names above the new total is still refused: someone typed it.</summary>
    [Fact]
    public void AnEditNamingARemainderAboveTheTotal_IsStillRefused()
    {
        var order = Typed(OrderPaymentMethod.BankTransfer, 750m);

        var edited = EditTo(order, 500m, 750m);

        Assert.Equal(OrderTrackingErrors.RemainingAboveTotal, edited.Error);
    }

    [Fact]
    public void AWebOrder_NeverHoldsARemainder()
    {
        var order = Web(OrderPaymentMethod.BankTransfer);

        Assert.Null(order.RemainingCollection);
        Assert.Equal(OrderTrackingErrors.RemainingOnlyForTransfer, order.SetRemainingCollection(5m, Now).Error);
        Assert.Null(order.RemainingCollection);

        order.ChangePayment(OrderPaymentMethod.BankTransfer, null, Now);
        Assert.Null(order.RemainingCollection);
    }
}
