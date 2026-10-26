using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>A piece of an order typed in the panel.</summary>
/// <param name="Id">The line this one replaces when an order is edited — it keeps its production stage. Null for a new one.</param>
/// <param name="CatalogProductId">
/// The catalogue product — every piece is one of the web shop's products. Null only for a piece of the order being
/// edited that the catalogue never knew (a web order's, copied by a resend): it stays the product it is.
/// </param>
/// <param name="MarkUpdated">"Güncellendi" switched on for this piece as an order is edited; ignored on a new order.</param>
public sealed record TrackedOrderLineRequest(
    int? Id,
    int? CatalogProductId,
    int Quantity,
    decimal UnitPrice,
    string? Personalization,
    string? Figure,
    string? ChainType,
    string? Size,
    string? Plating,
    string? StoneStyle,
    string? DesignTemplate,
    bool FontByImage,
    bool MarkUpdated = false
);

/// <summary>A customer's name and phone as a form sends them — an order's, and a customer record's.</summary>
public interface ICustomerNameAndPhone
{
    string CustomerName { get; }
    string Phone { get; }
}

/// <summary>An order as the panel's form sends it — for a new one and for an edit.</summary>
public interface ITrackedOrderForm : ICustomerNameAndPhone
{
    string City { get; }
    string District { get; }
    string AddressLine { get; }
    OrderPaymentMethod? PaymentMethod { get; }
    OrderPaymentStatus? PaymentStatus { get; }
    string? PaymentNote { get; }
    decimal ShippingFee { get; }
    string? GiftNote { get; }
    string? Note { get; }
    DateOnly? SpecialShipDate { get; }
    bool IsUrgent { get; }
    IReadOnlyList<TrackedOrderLineRequest> Lines { get; }
}

/// <summary>The form's rules, for the new order and the edit alike.</summary>
internal static class TrackedOrderFormRules
{
    public const int MaxLines = 50;
    public const int MaxQuantity = 99;
    public const decimal MaxMoney = 10_000_000m;

    public static void Apply<T>(AbstractValidator<T> validator, ILocalizer localizer)
        where T : ITrackedOrderForm
    {
        ApplyNameAndPhone(validator, localizer);

        // The province must be one of the 81, and the district one of that province's: "Avcılar" is not in Ankara.
        validator
            .RuleFor(x => x.City)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(city => TurkeyPlaces.FindCity(city) is not null)
            .WithMessage(localizer["Validation.OrderTracking.City.Unknown"])
            .WithName(localizer["PropertyName.City"]);

        validator
            .RuleFor(x => x.District)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must((form, district) => TurkeyPlaces.FindDistrict(form.City, district) is not null)
            .WithMessage(localizer["Validation.OrderTracking.District.NotInCity"])
            .WithName(localizer["PropertyName.District"])
            .When(x => TurkeyPlaces.FindCity(x.City) is not null);

        validator
            .RuleFor(x => x.AddressLine)
            .NotEmpty()
            .MaximumLength(TrackedOrder.AddressMaxLength)
            .WithName(localizer["PropertyName.Address"]);

        validator.RuleFor(x => x.PaymentMethod).IsInEnum().WithName(localizer["PropertyName.PaymentMethod"]);
        validator.RuleFor(x => x.PaymentStatus).IsInEnum().WithName(localizer["PropertyName.PaymentStatus"]);
        validator
            .RuleFor(x => x.PaymentNote)
            .MaximumLength(TrackedOrder.NoteMaxLength)
            .WithName(localizer["PropertyName.PaymentNote"]);
        validator
            .RuleFor(x => x.GiftNote)
            .MaximumLength(TrackedOrder.NoteMaxLength)
            .WithName(localizer["PropertyName.GiftNote"]);
        validator
            .RuleFor(x => x.Note)
            .MaximumLength(TrackedOrder.NoteMaxLength)
            .WithName(localizer["PropertyName.Note"]);
        validator
            .RuleFor(x => x.ShippingFee)
            .InclusiveBetween(0m, MaxMoney)
            .WithName(localizer["PropertyName.ShippingFee"]);

        validator
            .RuleFor(x => x.Lines)
            .NotEmpty()
            .Must(lines => lines.Count <= MaxLines)
            .WithMessage(localizer.Format("Validation.OrderTracking.Lines.TooMany", MaxLines))
            .WithName(localizer["PropertyName.Lines"]);

        validator
            .RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.CatalogProductId).GreaterThan(0).WithName(localizer["PropertyName.Product"]);
                line.RuleFor(l => l.Quantity)
                    .InclusiveBetween(1, MaxQuantity)
                    .WithName(localizer["PropertyName.Quantity"]);
                line.RuleFor(l => l.UnitPrice)
                    .InclusiveBetween(0m, MaxMoney)
                    .WithName(localizer["PropertyName.UnitPrice"]);
                line.RuleFor(l => l.Personalization)
                    .MaximumLength(TrackedOrderLine.PersonalizationMaxLength)
                    .WithName(localizer["PropertyName.Personalization"]);
                foreach (var (attribute, name) in AttributeSelectors)
                    line.RuleFor(attribute)
                        .MaximumLength(TrackedOrderLine.AttributeMaxLength)
                        .WithName(localizer[$"PropertyName.{name}"]);
            });
    }

    private static readonly (
        System.Linq.Expressions.Expression<Func<TrackedOrderLineRequest, string?>> Selector,
        string Name
    )[] AttributeSelectors =
    [
        (l => l.Figure, nameof(TrackedOrderLineRequest.Figure)),
        (l => l.ChainType, nameof(TrackedOrderLineRequest.ChainType)),
        (l => l.Size, nameof(TrackedOrderLineRequest.Size)),
        (l => l.Plating, nameof(TrackedOrderLineRequest.Plating)),
        (l => l.StoneStyle, nameof(TrackedOrderLineRequest.StoneStyle)),
        (l => l.DesignTemplate, nameof(TrackedOrderLineRequest.DesignTemplate)),
    ];

    /// <summary>The customer's name, and a phone the carrier's label can take — an order's and a customer record's alike.</summary>
    public static void ApplyNameAndPhone<T>(AbstractValidator<T> validator, ILocalizer localizer)
        where T : ICustomerNameAndPhone
    {
        validator
            .RuleFor(x => x.CustomerName)
            .NotEmpty()
            .MaximumLength(TrackedOrder.NameMaxLength)
            .WithName(localizer["PropertyName.CustomerName"]);

        // A number the carrier's label can carry: a Turkish mobile or landline, or a foreign one with its country code.
        validator
            .RuleFor(x => x.Phone)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(phone => PhoneOf(phone) is not null)
            .WithMessage(localizer["Validation.OrderTracking.Phone.Invalid"])
            .WithName(localizer["PropertyName.Phone"]);
    }

    /// <summary>The form's customer, in the list's own spelling of the province and district, the phone in E.164.</summary>
    public static OrderCustomer CustomerOf(ITrackedOrderForm form)
    {
        var city = TurkeyPlaces.FindCity(form.City) ?? form.City;
        return new OrderCustomer(
            form.CustomerName,
            PhoneOf(form.Phone) ?? form.Phone.Trim(),
            city,
            TurkeyPlaces.FindDistrict(city, form.District) ?? form.District,
            form.AddressLine
        );
    }

    /// <summary>The customer a typed name and phone are — the key an order saved with them carries.</summary>
    public static string CustomerKeyOf(string name, string phone) =>
        TrackedOrder.KeyOf(name, PhoneOf(phone) ?? phone.Trim());

    /// <summary>
    /// The one way a phone is stored, so a customer is found by it however it was typed: a Turkish number as
    /// <c>+90…</c>, a foreign one written with its country code (<c>+44 …</c>, <c>0044 …</c>) as <c>+44…</c>. Null for a
    /// number neither reads as — the form refuses it rather than print it on a parcel.
    /// </summary>
    public static string? PhoneOf(string phone)
    {
        // Only the plus and the digits: WhatsApp Desktop copies a number between direction marks.
        var typed = string.Concat(phone.Where(c => c is '+' or >= '0' and <= '9'));
        string international;
        if (typed.StartsWith('+'))
            international = typed[1..].DigitsOnly();
        else if (typed.StartsWith("00", StringComparison.Ordinal))
            international = typed[2..];
        else
            return AddressParser.NormalizePhone(typed);

        // The country code decides: ten digits after +32 are Belgian, never a Turkish number.
        if (international.StartsWith("90", StringComparison.Ordinal))
            return AddressParser.NormalizePhone(international);
        return international.Length is >= 8 and <= 15 ? "+" + international : null;
    }

    public static OrderTerms TermsOf(ITrackedOrderForm form) =>
        new(form.SpecialShipDate, form.IsUrgent, form.Note, form.PaymentNote);
}
