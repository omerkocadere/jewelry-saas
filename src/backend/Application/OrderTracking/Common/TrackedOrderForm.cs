using System.Linq.Expressions;
using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>A piece of an order typed in the panel.</summary>
/// <param name="Id">
/// The line this one replaces when an order is edited — it keeps its production stage, and on a web order the web shop's
/// own line id. Null for a new one.
/// </param>
/// <param name="CatalogProductId">
/// The catalogue product — every piece is one of the web shop's products. Null only for a piece of the order being
/// edited that the catalogue never knew (a web order's, or one copied by a resend): it stays the product it is.
/// </param>
/// <param name="Choices">
/// The values chosen for the piece, each with its column and the web-shop option it is picked under — two charms are
/// two figures. One entry for each list the form draws, a blank one being no choice, so a refusal is told on its list
/// (<c>Lines[i].Choices[j].Value</c>). Never an option no column takes: those are the web shop's, and the line keeps
/// the ones it holds.
/// </param>
public sealed record TrackedOrderLineRequest(
    int? Id,
    int? CatalogProductId,
    int Quantity,
    decimal UnitPrice,
    string? Personalization,
    IReadOnlyList<TrackedOrderLineChoiceRequest>? Choices,
    bool FontByImage
);

/// <summary>One value chosen for a piece in the form.</summary>
/// <param name="Option">The web-shop option it is picked under; none for a plating from the tenant's own list.</param>
public sealed record TrackedOrderLineChoiceRequest(LineField Field, string? Option, string? Value);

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

    /// <summary>
    /// What is left to collect at the door of a WhatsApp order paid by bank transfer — "kalan tahsilat". None keeps what the
    /// order holds (0 when it has just become a transfer); only a bank-transfer order may name one.
    /// </summary>
    decimal? RemainingCollection { get; }
    decimal ShippingFee { get; }
    string? GiftNote { get; }
    string? Note { get; }
    DateOnly? SpecialShipDate { get; }
    bool IsUrgent { get; }
    IReadOnlyList<TrackedOrderLineRequest> Lines { get; }
}

/// <summary>The form's rules, for the new order and the edit alike.</summary>
/// <remarks>
/// <b>On an edit, a customer field left as the order holds it passes as it stands</b> (<see cref="HoldCustomer{T}"/>),
/// and is saved as it stands (<see cref="CustomerOf"/>). A web order's is what ikas sent, which these rules never read: a
/// foreign city, a district the list spells otherwise, no phone. Only a field the tenant changed is checked and
/// respelt, so a save of the urgency alone neither fails on ikas's data nor rewrites it, which would mark the order.
/// </remarks>
internal static class TrackedOrderFormRules
{
    public const int MaxLines = 50;
    public const int MaxQuantity = 99;
    public const decimal MaxMoney = 10_000_000m;

    /// <summary>More choices than any product is sold with: two charms, a chain, a length, a plating and a stone.</summary>
    private const int MaxChoices = 20;

    private const string HeldCustomerKey = "OrderTracking.HeldCustomer";

    /// <summary>The customer the edited order holds, for the rules to leave unchanged fields alone.</summary>
    public static void HoldCustomer<T>(ValidationContext<T> context, OrderCustomer held) =>
        context.RootContextData[HeldCustomerKey] = held;

    /// <summary>Whether a field is new to the order: always on a new order, on an edit unless it is as the order holds it.</summary>
    private static bool Changed<T>(ValidationContext<T> context, Func<OrderCustomer, bool> kept) =>
        !(context.RootContextData.TryGetValue(HeldCustomerKey, out var held) && kept((OrderCustomer)held));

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
            .WithName(localizer["PropertyName.City"])
            .When((x, context) => Changed(context, held => held.City == x.City));

        validator
            .RuleFor(x => x.District)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must((form, district) => TurkeyPlaces.FindDistrict(form.City, district) is not null)
            .WithMessage(localizer["Validation.OrderTracking.District.NotInCity"])
            .WithName(localizer["PropertyName.District"])
            .When(
                (x, context) =>
                    TurkeyPlaces.FindCity(x.City) is not null
                    && Changed(context, held => held.City == x.City && held.District == x.District)
            );

        validator
            .RuleFor(x => x.AddressLine)
            .NotEmpty()
            .WithName(localizer["PropertyName.Address"])
            .When((x, context) => Changed(context, held => held.AddressLine == x.AddressLine));
        validator
            .RuleFor(x => x.AddressLine)
            .MaximumLength(TrackedOrder.AddressMaxLength)
            .WithName(localizer["PropertyName.Address"]);

        validator.RuleFor(x => x.PaymentMethod).IsInEnum().WithName(localizer["PropertyName.PaymentMethod"]);
        validator.RuleFor(x => x.PaymentStatus).IsInEnum().WithName(localizer["PropertyName.PaymentStatus"]);
        validator
            .RuleFor(x => x.PaymentNote)
            .MaximumLength(TrackedOrder.NoteMaxLength)
            .WithName(localizer["PropertyName.PaymentNote"]);
        ApplyRemainingCollection(validator, localizer, x => x.RemainingCollection, x => x.PaymentMethod);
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
                line.RuleFor(l => l.Choices)
                    .Must(choices => choices is null || choices.Count <= MaxChoices)
                    .WithName(localizer["PropertyName.Choice"]);
                line.RuleForEach(l => l.Choices)
                    .ChildRules(choice =>
                    {
                        // A column of the sheet. The letters are the piece's free text, and an option no column takes
                        // is the web shop's, never the form's: the line keeps the ones it holds.
                        choice
                            .RuleFor(c => c.Field)
                            .IsInEnum()
                            .Must(field => field is not (LineField.Personalization or LineField.Ignored))
                            .WithName(localizer["PropertyName.LineField"]);
                        choice
                            .RuleFor(c => c.Option)
                            .MaximumLength(TrackedOrderLine.AttributeMaxLength)
                            .WithName(localizer["PropertyName.Choice"]);
                        choice
                            .RuleFor(c => c.Value)
                            .MaximumLength(TrackedOrderLine.AttributeMaxLength)
                            .WithName(localizer["PropertyName.Choice"]);
                    });
            });
    }

    /// <summary>
    /// What is left to collect at the door: money, and only of an order paid by bank transfer. That it is no more than the
    /// order's total, and that the order is a WhatsApp one, is the order's own rule (<see cref="TrackedOrder"/>).
    /// </summary>
    public static void ApplyRemainingCollection<T>(
        AbstractValidator<T> validator,
        ILocalizer localizer,
        Expression<Func<T, decimal?>> remaining,
        Func<T, OrderPaymentMethod?> method
    )
    {
        validator.RuleFor(remaining).InclusiveBetween(0m, MaxMoney).WithName(localizer["PropertyName.RemainingCollection"]);
        validator
            .RuleFor(remaining)
            .Null()
            .WithMessage(localizer["Validation.OrderTracking.RemainingCollection.OnlyForTransfer"])
            .WithName(localizer["PropertyName.RemainingCollection"])
            .When(x => method(x) != OrderPaymentMethod.BankTransfer);
    }

    /// <summary>The customer's name, and a phone the carrier's label can take — an order's and a customer record's alike.</summary>
    public static void ApplyNameAndPhone<T>(AbstractValidator<T> validator, ILocalizer localizer)
        where T : ICustomerNameAndPhone
    {
        validator
            .RuleFor(x => x.CustomerName)
            .NotEmpty()
            .WithName(localizer["PropertyName.CustomerName"])
            .When((x, context) => Changed(context, held => held.Name == x.CustomerName));
        validator
            .RuleFor(x => x.CustomerName)
            .MaximumLength(TrackedOrder.NameMaxLength)
            .WithName(localizer["PropertyName.CustomerName"]);

        // A number the carrier's label can carry: a Turkish mobile or landline, or a foreign one with its country code.
        validator
            .RuleFor(x => x.Phone)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(phone => PhoneOf(phone) is not null)
            .WithMessage(localizer["Validation.OrderTracking.Phone.Invalid"])
            .WithName(localizer["PropertyName.Phone"])
            .When((x, context) => Changed(context, held => held.Phone == x.Phone));
    }

    /// <summary>
    /// The form's customer, in the list's own spelling of the province and district, the phone in E.164 — each field
    /// <paramref name="held"/> holds as typed kept as it is.
    /// </summary>
    public static OrderCustomer CustomerOf(ITrackedOrderForm form, OrderCustomer? held = null)
    {
        var city = form.City == held?.City ? form.City : TurkeyPlaces.FindCity(form.City) ?? form.City;
        var district =
            form.City == held?.City && form.District == held.District
                ? form.District
                : TurkeyPlaces.FindDistrict(city, form.District) ?? form.District;
        return new OrderCustomer(
            form.CustomerName,
            form.Phone == held?.Phone ? form.Phone : PhoneOf(form.Phone) ?? form.Phone.Trim(),
            city,
            district,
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

    /// <param name="paymentNoteId">The entry the form's payment note names, resolved by the handler (<see cref="PaymentNotes"/>).</param>
    public static OrderTerms TermsOf(ITrackedOrderForm form, int? paymentNoteId) =>
        new(form.SpecialShipDate, form.IsUrgent, form.Note, paymentNoteId);
}
