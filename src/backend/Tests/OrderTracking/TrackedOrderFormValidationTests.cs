using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.RecordShipment;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>What an order typed in the panel must be before it is saved — "hata yapamasın".</summary>
public class TrackedOrderFormValidationTests
{
    private static readonly CreateTrackedOrderCommandValidator Validator = new(
        new FakeLocalizer(),
        new FixedTimeProvider(new DateTimeOffset(2026, 10, 15, 9, 0, 0, TimeSpan.Zero))
    );

    private static readonly TrackedOrderLineRequest Necklace = new(
        null,
        CatalogProductId: 7,
        Quantity: 1,
        UnitPrice: 1559m,
        Personalization: "N K C",
        Figure: "Nazar",
        ChainType: null,
        Size: "50 cm",
        Plating: null,
        StoneStyle: null,
        DesignTemplate: null,
        FontByImage: false
    );

    private static CreateTrackedOrderCommand Order(
        string city = "İstanbul",
        string district = "Avcılar",
        string phone = "0532 123 45 67"
    ) =>
        new()
        {
            CustomerName = "Ayşe Yılmaz",
            Phone = phone,
            City = city,
            District = district,
            AddressLine = "Merkez Mah. Fırın Sok. No:5",
            Lines = [Necklace],
        };

    [Fact]
    public void AWholeOrder_IsValid() => Validator.TestValidate(Order()).ShouldNotHaveAnyValidationErrors();

    /// <summary>The mistake from the meeting: Avcılar picked, Ankara picked.</summary>
    [Fact]
    public void ADistrictOfAnotherProvince_IsRefused() =>
        Validator
            .TestValidate(Order(city: "Ankara", district: "Avcılar"))
            .ShouldHaveValidationErrorFor(x => x.District);

    [Fact]
    public void AProvinceNotOnTheList_IsRefused() =>
        Validator.TestValidate(Order(city: "Atlantis")).ShouldHaveValidationErrorFor(x => x.City);

    [Theory]
    [InlineData("123")]
    [InlineData("")]
    public void APhoneNumberTooShort_IsRefused(string phone) =>
        Validator.TestValidate(Order(phone: phone)).ShouldHaveValidationErrorFor(x => x.Phone);

    [Fact]
    public void AnOrderOfNothing_IsRefused() =>
        Validator.TestValidate(Order() with { Lines = [] }).ShouldHaveValidationErrorFor(x => x.Lines);

    [Fact]
    public void ALineOfNone_IsRefused() =>
        Validator
            .TestValidate(Order() with { Lines = [Necklace with { Quantity = 0 }] })
            .ShouldHaveValidationErrorFor("Lines[0].Quantity");

    [Fact]
    public void AnOrderPlacedTomorrow_IsRefused() =>
        Validator
            .TestValidate(Order() with { OrderedAt = new DateTimeOffset(2026, 10, 16, 9, 0, 0, TimeSpan.Zero) })
            .ShouldHaveValidationErrorFor(x => x.OrderedAt);
}

/// <summary>A typed order's parcel, as the shop records it.</summary>
public class TrackedOrderShipmentValidationTests
{
    private static readonly RecordTrackedOrderShipmentCommandValidator Validator = new(new FakeLocalizer());

    private static readonly DateOnly Shipped = new(2026, 10, 20);

    /// <summary>A parcel is delivered or it comes back — never both.</summary>
    [Fact]
    public void AParcel_IsNotDeliveredAndReturned() =>
        Validator
            .TestValidate(
                new RecordTrackedOrderShipmentCommand(1, "DHL", "123", Shipped, Shipped.AddDays(2), Shipped.AddDays(3))
            )
            .ShouldHaveValidationErrorFor(x => x.ReturnedOn);

    /// <summary>A parcel comes back after it left.</summary>
    [Fact]
    public void AParcel_ComesBackAfterItLeft() =>
        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, "DHL", "123", Shipped, null, Shipped.AddDays(-1)))
            .ShouldHaveValidationErrorFor(x => x.ReturnedOn);

    [Fact]
    public void AReturnedParcel_IsValid() =>
        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, "DHL", "123", Shipped, null, Shipped.AddDays(4)))
            .ShouldNotHaveAnyValidationErrors();

    /// <summary>A day at the calendar's edge is refused, not thrown on when it becomes the shop's midnight.</summary>
    [Fact]
    public void ADayOutsideTheCalendar_IsRefused()
    {
        var result = Validator.TestValidate(
            new RecordTrackedOrderShipmentCommand(1, "DHL", "123", DateOnly.MinValue, null, DateOnly.MinValue)
        );
        result.ShouldHaveValidationErrorFor(x => x.ShippedOn);
        result.ShouldHaveValidationErrorFor(x => x.ReturnedOn);
    }
}

/// <summary>An edit of a typed order.</summary>
public class TrackedOrderEditValidationTests
{
    /// <summary>The shop's answer is one of the two the form offers — a number past them is not "another customer".</summary>
    [Fact]
    public void AnUnknownCustomerChange_IsRefused() =>
        new KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder.UpdateTrackedOrderCommandValidator(
            new FakeLocalizer()
        )
            .TestValidate(
                new KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder.UpdateTrackedOrderCommand
                {
                    CustomerChange = (KuyumSmart.Domain.OrderTracking.CustomerChange)99,
                }
            )
            .ShouldHaveValidationErrorFor(x => x.CustomerChange);
}

/// <summary>The order list's own question.</summary>
public class TrackedOrderListValidationTests
{
    private static readonly KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders.GetTrackedOrdersQueryValidator Validator =
        new(new FakeLocalizer());

    /// <summary>A period that ends before it starts is a mistake, not an empty list.</summary>
    [Fact]
    public void ABackwardsPeriod_IsRefused() =>
        Validator
            .TestValidate(
                new KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders.GetTrackedOrdersQuery
                {
                    From = new DateOnly(2026, 10, 21),
                    To = new DateOnly(2026, 10, 20),
                }
            )
            .ShouldHaveValidationErrorFor(x => x.To);
}
