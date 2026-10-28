using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers;

/// <summary>A customer record as the customers page's dialog sends it — the address may wait for the first order.</summary>
public interface IWhatsAppCustomerForm : ICustomerNameAndPhone
{
    string? City { get; }
    string? District { get; }
    string? AddressLine { get; }
    string? Note { get; }
}

internal static class WhatsAppCustomerFormRules
{
    /// <summary>The order form's name and phone; a place, when one is given, that exists — "Avcılar" is not in Ankara.</summary>
    public static void Apply<T>(AbstractValidator<T> validator, ILocalizer localizer)
        where T : IWhatsAppCustomerForm
    {
        TrackedOrderFormRules.ApplyNameAndPhone(validator, localizer);

        validator
            .RuleFor(x => x.City)
            .NotEmpty()
            .When(x => !string.IsNullOrWhiteSpace(x.District))
            .WithName(localizer["PropertyName.City"]);
        validator
            .RuleFor(x => x.City)
            .Must(city => TurkeyPlaces.FindCity(city!) is not null)
            .When(x => !string.IsNullOrWhiteSpace(x.City))
            .WithMessage(localizer["Validation.OrderTracking.City.Unknown"])
            .WithName(localizer["PropertyName.City"]);
        validator
            .RuleFor(x => x.District)
            .Must((form, district) => TurkeyPlaces.FindDistrict(form.City!, district!) is not null)
            .When(x => !string.IsNullOrWhiteSpace(x.District) && TurkeyPlaces.FindCity(x.City ?? "") is not null)
            .WithMessage(localizer["Validation.OrderTracking.District.NotInCity"])
            .WithName(localizer["PropertyName.District"]);
        validator
            .RuleFor(x => x.AddressLine)
            .MaximumLength(TrackedOrder.AddressMaxLength)
            .WithName(localizer["PropertyName.Address"]);
        validator
            .RuleFor(x => x.Note)
            .MaximumLength(WhatsAppCustomer.NoteMaxLength)
            .WithName(localizer["PropertyName.Note"]);
    }

    /// <summary>The phone as an order stores it.</summary>
    public static string PhoneOf(IWhatsAppCustomerForm form) =>
        TrackedOrderFormRules.PhoneOf(form.Phone) ?? form.Phone.Trim();

    /// <summary>The place in the list's own spelling, as an order's; nothing typed is nothing.</summary>
    public static (string? City, string? District, string? AddressLine) PlaceOf(IWhatsAppCustomerForm form)
    {
        var city = string.IsNullOrWhiteSpace(form.City) ? null : TurkeyPlaces.FindCity(form.City) ?? form.City.Trim();
        string? district = null;
        if (!string.IsNullOrWhiteSpace(form.District))
            district = (city is null ? null : TurkeyPlaces.FindDistrict(city, form.District)) ?? form.District.Trim();
        var line = string.IsNullOrWhiteSpace(form.AddressLine) ? null : form.AddressLine.Trim();
        return (city, district, line);
    }
}
