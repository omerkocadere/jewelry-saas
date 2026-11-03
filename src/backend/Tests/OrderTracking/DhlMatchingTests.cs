using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The rules that tie a DHL parcel to an order by itself — exactly one order fits, on name, province, amount and day — and
/// the ranking of suggestions when none does. Every name here is invented.
/// </summary>
public class DhlMatchingTests
{
    private static readonly DateOnly ShipDay = new(2026, 10, 30);

    private static int _nextId;

    private static DhlParcelData Parcel(
        string name = "AYŞE DEMİR",
        string city = "AFYON",
        decimal door = 1500m,
        string? reference = null
    ) =>
        new(
            "123456789012",
            ShipDay,
            reference,
            name,
            city,
            door,
            "Gönderi yolda",
            "Yolda",
            null,
            null,
            null,
            "SUBE.NET"
        );

    private static MatchCandidate Order(
        string name = "Ayşe Demir",
        string city = "Afyonkarahisar",
        decimal total = 1500m,
        OrderPaymentMethod? method = OrderPaymentMethod.CashOnDelivery,
        decimal? expected = -1m,
        OrderChannel channel = OrderChannel.WhatsApp,
        TrackedOrderStatus status = TrackedOrderStatus.Open,
        int daysBeforeShip = 3,
        string? tracking = null,
        bool holdsParcel = false,
        int? number = null
    )
    {
        var id = ++_nextId;
        return new MatchCandidate(
            id,
            number ?? id,
            channel,
            status,
            ShipDay.AddDays(-daysBeforeShip),
            name,
            city,
            method,
            expected == -1m ? total : expected,
            total,
            tracking,
            holdsParcel
        );
    }

    [Fact]
    public void NameKey_FoldsTurkishLetters_AndWordOrder()
    {
        Assert.Equal(DhlMatching.NameKey("şahin ilknur"), DhlMatching.NameKey("İLKNUR ŞAHİN"));
        Assert.Equal(DhlMatching.NameKey("Isik"), DhlMatching.NameKey("IŞIK"));
        Assert.Equal("demir zeynep", DhlMatching.NameKey("  ZEYNEP,  Demir. "));
    }

    [Fact]
    public void IkasOrderNumberOf_ReadsTheMiddleNumber()
    {
        Assert.Equal(2822, DhlMatching.IkasOrderNumberOf("IK-680901-2822-1"));
        Assert.Null(DhlMatching.IkasOrderNumberOf("RF100000001"));
        Assert.Null(DhlMatching.IkasOrderNumberOf("72100000001"));
        Assert.Null(DhlMatching.IkasOrderNumberOf(null));
    }

    [Fact]
    public void ProvinceOf_KnowsDhlsShortNames()
    {
        Assert.Equal("Afyonkarahisar", DhlMatching.ProvinceOf("AFYON"));
        Assert.Equal("Kahramanmaraş", DhlMatching.ProvinceOf("K.MARAŞ"));
        Assert.Null(DhlMatching.ProvinceOf("DHL"));
    }

    [Fact]
    public void ExactlyOneFit_TiesAutomatically()
    {
        var fit = Order();
        var other = Order(name: "Mehmet Kaya");

        Assert.Equal(fit.OrderId, DhlMatching.AutoMatch(Parcel(), [fit, other], 60));
    }

    [Fact]
    public void TwoFits_TieNothing() =>
        Assert.Null(DhlMatching.AutoMatch(Parcel(), [Order(), Order(daysBeforeShip: 10)], 60));

    [Fact]
    public void TheNameIsTheSameWords_InAnyOrder_AndTheProvinceMayBeSpelledDhlsWay()
    {
        var fit = Order(name: "demir ayşe");

        Assert.Equal(fit.OrderId, DhlMatching.AutoMatch(Parcel(), [fit], 60));
    }

    [Theory]
    [InlineData("Mehmet Kaya", "Afyonkarahisar", 1500)]
    [InlineData("Ayşe Demir", "İzmir", 1500)]
    [InlineData("Ayşe Demir", "Afyonkarahisar", 1400)]
    [InlineData("Ayşe Demir Kaya", "Afyonkarahisar", 1500)]
    public void AnOrderThatDisagreesOnNameCityOrAmount_IsNotTied(string name, string city, int total) =>
        Assert.Null(DhlMatching.AutoMatch(Parcel(), [Order(name: name, city: city, total: total)], 60));

    [Fact]
    public void AnOrderOlderThanTheWindow_IsNotTied()
    {
        Assert.Null(DhlMatching.AutoMatch(Parcel(), [Order(daysBeforeShip: 61)], 60));
        Assert.NotNull(DhlMatching.AutoMatch(Parcel(), [Order(daysBeforeShip: 60)], 60));
    }

    [Fact]
    public void AnOrderAfterTheShipDay_IsNotTied()
    {
        Assert.Null(DhlMatching.AutoMatch(Parcel(), [Order(daysBeforeShip: -1)], 60));
        Assert.NotNull(DhlMatching.AutoMatch(Parcel(), [Order(daysBeforeShip: 0)], 60));
    }

    [Fact]
    public void ACancelledOrShippedOrder_IsNotTied()
    {
        Assert.Null(DhlMatching.AutoMatch(Parcel(), [Order(status: TrackedOrderStatus.Cancelled)], 60));
        Assert.Null(DhlMatching.AutoMatch(Parcel(), [Order(status: TrackedOrderStatus.Shipped)], 60));
        Assert.Null(DhlMatching.AutoMatch(Parcel(), [Order(holdsParcel: true)], 60));
        Assert.Null(DhlMatching.AutoMatch(Parcel(), [Order(tracking: "999")], 60));
    }

    [Fact]
    public void AWebOrder_IsNeverTiedByName() =>
        Assert.Null(DhlMatching.AutoMatch(Parcel(), [Order(channel: OrderChannel.Web)], 60));

    [Fact]
    public void ABankTransferRemainder_IsTheAmountCompared()
    {
        var order = Order(total: 1500m, method: OrderPaymentMethod.BankTransfer, expected: 750m);

        Assert.Equal(order.OrderId, DhlMatching.AutoMatch(Parcel(door: 750m), [order], 60));
        Assert.Null(DhlMatching.AutoMatch(Parcel(door: 1500m), [order], 60));
    }

    [Fact]
    public void NoPaymentMethod_NeverTiesAutomatically()
    {
        var order = Order(method: null, expected: null);

        Assert.Null(DhlMatching.AutoMatch(Parcel(), [order], 60));
        Assert.Null(DhlMatching.AutoMatch(Parcel(door: 0m), [order], 60));
    }

    [Fact]
    public void ACardPaidOrder_IsTiedToAParcelWithNothingToCollect()
    {
        var order = Order(method: OrderPaymentMethod.CreditCard, expected: 0m);

        Assert.Equal(order.OrderId, DhlMatching.AutoMatch(Parcel(door: 0m), [order], 60));
    }

    [Fact]
    public void Suggest_PutsTheCustomersTwoOrdersFirst_WhenTheirSumFits()
    {
        var first = Order(total: 1500m, daysBeforeShip: 5);
        var second = Order(total: 1500m, daysBeforeShip: 2);
        var elsewhere = Order(name: "Ayşe Demir", city: "İzmir", total: 3000m);

        var suggestions = DhlMatching.Suggest(Parcel(door: 3000m), [first, second, elsewhere], 5);

        var best = suggestions[0];
        Assert.Equal([first.OrderId, second.OrderId], best.Orders.Select(o => o.OrderId).Order());
        Assert.Equal(NameAgreement.Same, best.Name);
        Assert.True(best.CityAgrees);
        Assert.True(best.AmountAgrees);
        Assert.Equal(3000m, best.OrdersAmount);
    }

    [Fact]
    public void Suggest_OffersAPartialName_WithItsAgreement()
    {
        var order = Order(name: "Zeynep Arslan");

        var suggestion = Assert.Single(DhlMatching.Suggest(Parcel(name: "ZEYNEP ARSLAN DEMİR"), [order], 5));

        Assert.Equal(NameAgreement.Partial, suggestion.Name);
        Assert.True(suggestion.CityAgrees);
        Assert.True(suggestion.AmountAgrees);
        Assert.Equal(order.OrderId, Assert.Single(suggestion.Orders).OrderId);
    }

    [Fact]
    public void Suggest_OffersANearSpelling_OfTheSameWordCount()
    {
        var suggestion = Assert.Single(DhlMatching.Suggest(Parcel(name: "AYSE DEMIRR"), [Order()], 5));

        Assert.Equal(NameAgreement.Near, suggestion.Name);
    }

    [Fact]
    public void Suggest_SkipsWhatCannotBeTied_AndWhatAgreesOnNothing()
    {
        var cancelled = Order(status: TrackedOrderStatus.Cancelled);
        var holds = Order(holdsParcel: true);
        var afterShipDay = Order(daysBeforeShip: -1);
        var stranger = Order(name: "Mehmet Kaya", city: "İzmir", total: 900m);
        var onlyTheCity = Order(name: "Mehmet Kaya", total: 900m);

        Assert.Empty(DhlMatching.Suggest(Parcel(), [cancelled, holds, afterShipDay, stranger, onlyTheCity], 5));
    }

    [Fact]
    public void Suggest_KeepsAStrangerWhoseCityAndAmountBothAgree_BelowAMatchingName()
    {
        var sameName = Order(city: "İzmir", total: 900m);
        var cityAndAmount = Order(name: "Mehmet Kaya");

        var suggestions = DhlMatching.Suggest(Parcel(), [cityAndAmount, sameName], 5);

        Assert.Equal(NameAgreement.Different, suggestions.Single(s => s.Orders[0].OrderId == cityAndAmount.OrderId).Name);
        Assert.Equal(sameName.OrderId, suggestions[0].Orders[0].OrderId);
    }

    [Fact]
    public void Suggest_SuggestsAWebOrderAndOneOlderThanTheWindow()
    {
        var web = Order(channel: OrderChannel.Web, daysBeforeShip: 90);

        Assert.Equal(web.OrderId, Assert.Single(DhlMatching.Suggest(Parcel(), [web], 5)).Orders[0].OrderId);
    }

    [Fact]
    public void Suggest_RanksByScore_ThenByTheNewestOrder_AndTakesOnlyWhatIsAsked()
    {
        var older = Order(daysBeforeShip: 9);
        var newer = Order(daysBeforeShip: 1);
        var weaker = Order(total: 900m, daysBeforeShip: 0);

        var suggestions = DhlMatching.Suggest(Parcel(), [older, weaker, newer], 2);

        Assert.Equal([newer.OrderId, older.OrderId], suggestions.Select(s => s.Orders[0].OrderId));
    }

    [Fact]
    public void Suggest_NeverPairsOrdersOfTwoCustomers_OrWhenNothingIsToBeCollected()
    {
        var one = Order(name: "Ayşe Demir", total: 1500m);
        var two = Order(name: "Mehmet Kaya", total: 1500m);
        var free = Order(method: OrderPaymentMethod.CreditCard, total: 700m, expected: 0m);
        var free2 = Order(method: OrderPaymentMethod.CreditCard, total: 800m, expected: 0m);

        Assert.All(DhlMatching.Suggest(Parcel(door: 3000m), [one, two], 5), s => Assert.Single(s.Orders));
        Assert.All(DhlMatching.Suggest(Parcel(door: 0m), [free, free2], 5), s => Assert.Single(s.Orders));
    }

    [Fact]
    public void MatchCandidate_Of_ReadsTheOrder()
    {
        var order = TrackedOrder
            .Enter(
                7,
                new DateTimeOffset(2026, 10, 27, 21, 30, 0, TimeSpan.Zero),
                new OrderCustomer("Ayşe Demir", "+905321234567", "Afyonkarahisar", "Merkez", "Gül sk. 3"),
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CashOnDelivery,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1500m, new LineAttributes("O"), ExternalLineId: "l-1")],
                1,
                new DateTimeOffset(2026, 10, 27, 21, 30, 0, TimeSpan.Zero)
            )
            .Value;

        var candidate = MatchCandidate.Of(order, new DateOnly(2026, 10, 28));

        Assert.Equal(7, candidate.Number);
        Assert.Equal(new DateOnly(2026, 10, 28), candidate.OrderedOn);
        Assert.Equal(OrderChannel.WhatsApp, candidate.Channel);
        Assert.Equal(TrackedOrderStatus.Open, candidate.Status);
        Assert.Equal("Ayşe Demir", candidate.CustomerName);
        Assert.Equal("Afyonkarahisar", candidate.City);
        Assert.Equal(1500m, candidate.ExpectedDoorAmount);
        Assert.Equal(1500m, candidate.Total);
        Assert.Null(candidate.TrackingNumber);
        Assert.False(candidate.HoldsParcel);
    }
}
