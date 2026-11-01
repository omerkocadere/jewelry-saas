using System.Globalization;
using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.RecordShipment;
using KuyumSmart.Domain.OrderTracking;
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
        Choices: [new(LineField.Figure, "Figür Çeşitleri", "Nazar"), new(LineField.Size, "Zincir Uzunluğu", "50 cm")],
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

    /// <summary>A number the form cannot read is refused — "53546112181" is neither a mobile nor a landline.</summary>
    [Theory]
    [InlineData("53546112181")]
    [InlineData("1234567890")]
    [InlineData("+90 123")]
    public void AnUnreadablePhone_IsRefused(string phone) =>
        Validator.TestValidate(Order(phone: phone)).ShouldHaveValidationErrorFor(x => x.Phone);

    /// <summary>A customer abroad writes their country code.</summary>
    [Theory]
    [InlineData("+44 7911 123456")]
    [InlineData("0049 151 23456789")]
    public void AForeignPhone_WithItsCountryCode_IsTaken(string phone) =>
        Validator.TestValidate(Order(phone: phone)).ShouldNotHaveValidationErrorFor(x => x.Phone);

    /// <summary>One way each number is stored: the key a customer is found by never depends on how it was typed.</summary>
    [Theory]
    [InlineData("0555 441 40 42", "+905554414042")]
    [InlineData("+90 555 441 40 42", "+905554414042")]
    [InlineData("+44 7911 123456", "+447911123456")]
    [InlineData("0044 7911 123456", "+447911123456")]
    [InlineData("0090 532 123 45 67", "+905321234567")]
    // Ten digits after a foreign country code read as a Turkish number too: the + says which it is.
    [InlineData("+32 2 123 45 67", "+3221234567")]
    [InlineData("+43 1 2345678", "+4312345678")]
    // WhatsApp Desktop copies a number between direction marks.
    [InlineData("\u202A+44 7911 123456\u202C", "+447911123456")]
    [InlineData("53546112181", null)]
    [InlineData("+90 123", null)]
    public void APhone_IsStoredOneWay(string typed, string? stored) =>
        Assert.Equal(stored, TrackedOrderFormRules.PhoneOf(typed));

    [Fact]
    public void AnOrderOfNothing_IsRefused() =>
        Validator.TestValidate(Order() with { Lines = [] }).ShouldHaveValidationErrorFor(x => x.Lines);

    [Fact]
    public void ALineOfNone_IsRefused() =>
        Validator
            .TestValidate(Order() with { Lines = [Necklace with { Quantity = 0 }] })
            .ShouldHaveValidationErrorFor("Lines[0].Quantity");

    /// <summary>
    /// A piece's choice fills one of the sheet's columns: the letters are free text, an option no column takes is the web
    /// shop's and never the form's, and a number past the columns is none.
    /// </summary>
    [Theory]
    [InlineData(LineField.Personalization)]
    [InlineData(LineField.Ignored)]
    [InlineData((LineField)0)]
    [InlineData((LineField)99)]
    public void AChoiceInNoColumn_IsRefused(LineField field) =>
        Validator
            .TestValidate(
                Order() with
                {
                    Lines = [Necklace with { Choices = [new(field, "Hediye paketi", "Kutulu")] }],
                }
            )
            .ShouldHaveValidationErrorFor("Lines[0].Choices[0].Field");

    /// <summary>An option or a value longer than its column holds is refused, on the choice it is.</summary>
    [Fact]
    public void AChoiceLongerThanItsColumn_IsRefused()
    {
        var tooLong = new string('a', TrackedOrderLine.AttributeMaxLength + 1);
        var result = Validator.TestValidate(
            Order() with
            {
                Lines =
                [
                    Necklace with
                    {
                        Choices =
                        [
                            new(LineField.Size, tooLong, "50 cm"),
                            new(LineField.Figure, "Figür Çeşitleri", tooLong),
                        ],
                    },
                ],
            }
        );

        result.ShouldHaveValidationErrorFor("Lines[0].Choices[0].Option");
        result.ShouldHaveValidationErrorFor("Lines[0].Choices[1].Value");
    }

    [Fact]
    public void AnOrderPlacedTomorrow_IsRefused() =>
        Validator
            .TestValidate(Order() with { OrderedAt = new DateTimeOffset(2026, 10, 16, 9, 0, 0, TimeSpan.Zero) })
            .ShouldHaveValidationErrorFor(x => x.OrderedAt);

    /// <summary>"Not before this day" is no earlier than the order — the day the form says, or today.</summary>
    [Fact]
    public void AShipAfterDayBeforeTheOrder_IsRefused()
    {
        var placed = new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);
        Validator
            .TestValidate(Order() with { OrderedAt = placed, SpecialShipDate = new(2026, 10, 11) })
            .ShouldHaveValidationErrorFor(x => x.SpecialShipDate);
        Validator
            .TestValidate(Order() with { OrderedAt = placed, SpecialShipDate = new(2026, 10, 12) })
            .ShouldNotHaveValidationErrorFor(x => x.SpecialShipDate);
        Validator
            .TestValidate(Order() with { SpecialShipDate = new(2026, 10, 14) })
            .ShouldHaveValidationErrorFor(x => x.SpecialShipDate);
    }
}

/// <summary>A typed order's parcel, as the tenant records it.</summary>
public class TrackedOrderShipmentValidationTests
{
    // The sync rules never read the order: its day is ValidateAsync's read, run against a database in OrderDaysTests.
    private static readonly RecordTrackedOrderShipmentCommandValidator Validator = new(
        new FakeLocalizer(),
        new FixedTimeProvider(new DateTimeOffset(2026, 10, 29, 9, 0, 0, TimeSpan.Zero)),
        context: null!
    );

    private static readonly DateOnly Shipped = new(2026, 10, 20);

    /// <summary>
    /// Nothing has happened to a parcel tomorrow — the tenant's tomorrow, not UTC's: the day it left, arrived or came back
    /// is no later than today.
    /// </summary>
    [Fact]
    public void ADayToCome_IsRefused()
    {
        var leaving = Validator.TestValidate(
            new RecordTrackedOrderShipmentCommand(1, "DHL", "123", new(2026, 10, 30), null)
        );
        leaving.ShouldHaveValidationErrorFor(x => x.ShippedOn);

        var arriving = Validator.TestValidate(
            new RecordTrackedOrderShipmentCommand(1, "DHL", "123", new(2026, 10, 29), new(2026, 10, 30))
        );
        arriving.ShouldNotHaveValidationErrorFor(x => x.ShippedOn);
        arriving.ShouldHaveValidationErrorFor(x => x.DeliveredOn);

        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, "DHL", "123", new(2026, 10, 29), null, new(2026, 10, 30)))
            .ShouldHaveValidationErrorFor(x => x.ReturnedOn);
    }

    /// <summary>
    /// The day the parcel left has no lower bound: an order is often typed after its parcel went, so the day may be long
    /// gone — and, against the order's own day, before it (<c>OrderDaysTests</c>, which reads the order).
    /// </summary>
    [Fact]
    public void AShipDayLongGone_IsValid() =>
        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, "DHL", "123", new(2026, 1, 5), null))
            .ShouldNotHaveAnyValidationErrors();

    /// <summary>"Kargo bilgisini kaldır" sends a parcel with nothing in it — nothing to refuse.</summary>
    [Fact]
    public void AnEmptyParcel_IsValid() =>
        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, null, null, null, null))
            .ShouldNotHaveAnyValidationErrors();

    /// <summary>A parcel delivered or back on a day nobody wrote down it left — the day stays empty, never wrong.</summary>
    [Fact]
    public void ADeliveryOrAReturn_WithNoShipDay_IsValid()
    {
        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, "DHL", null, null, Shipped))
            .ShouldNotHaveAnyValidationErrors();
        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, "DHL", null, null, null, Shipped))
            .ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>
    /// #1206: a carrier saved with its day cleared left an order "Hazırlanıyor" holding DHL and no parcel. A carrier or a
    /// tracking number with no day at all — not the day it left, nor one it arrived or came back — is no parcel yet, and
    /// the ship day is asked for; spaces are none. (Whether ikas holds the day is ValidateAsync's read, run against a
    /// database in <c>WebOrderShipmentTests</c>.)
    /// </summary>
    [Fact]
    public void ACarrierOrATrackingNumber_WithNoDayAtAll_AsksForTheShipDay()
    {
        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, "DHL eCommerce", null, null, null))
            .ShouldHaveValidationErrorFor(x => x.ShippedOn);
        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, null, "815962074690", null, null))
            .ShouldHaveValidationErrorFor(x => x.ShippedOn);

        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, "  ", " ", null, null))
            .ShouldNotHaveAnyValidationErrors();
        Validator
            .TestValidate(new RecordTrackedOrderShipmentCommand(1, "DHL eCommerce", null, Shipped, null))
            .ShouldNotHaveAnyValidationErrors();
    }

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

    /// <summary>A day at the calendar's edge is refused, not thrown on when it becomes the tenant's midnight.</summary>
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

/// <summary>An edit of an order, either channel.</summary>
public class TrackedOrderEditValidationTests
{
    // The sync rules never read the order: that read is ValidateAsync's, run against a database in WebOrderEditTests.
    private static readonly KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder.UpdateTrackedOrderCommandValidator EditValidator =
        new(new FakeLocalizer(), TimeProvider.System, context: null!);

    /// <summary>The tenant's answer is one of the two the form offers — a number past them is not "another customer".</summary>
    [Fact]
    public void AnUnknownCustomerChange_IsRefused() =>
        EditValidator
            .TestValidate(
                new KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder.UpdateTrackedOrderCommand
                {
                    CustomerChange = (KuyumSmart.Domain.OrderTracking.CustomerChange)99,
                }
            )
            .ShouldHaveValidationErrorFor(x => x.CustomerChange);

    /// <summary>A web order's total is the figure the tenant types — money: never below nothing, never past the form's ceiling.</summary>
    [Theory]
    [InlineData("-0.01")]
    [InlineData("10000000.01")]
    public void ATotalOutsideTheMoneyRange_IsRefused(string total) =>
        EditValidator
            .TestValidate(
                new KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder.UpdateTrackedOrderCommand
                {
                    Total = decimal.Parse(total, CultureInfo.InvariantCulture),
                }
            )
            .ShouldHaveValidationErrorFor(x => x.Total);

    /// <summary>No total is no change to it — a typed order's form never sends one.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("1376.55")]
    public void ANoTotalOrAnOrdinaryOne_IsAccepted(string? total) =>
        EditValidator
            .TestValidate(
                new KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder.UpdateTrackedOrderCommand
                {
                    Total = total is null ? null : decimal.Parse(total, CultureInfo.InvariantCulture),
                }
            )
            .ShouldNotHaveValidationErrorFor(x => x.Total);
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
