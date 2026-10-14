using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Common;

/// <summary>The fields a customer card carries, on whichever command is writing them.</summary>
/// <remarks>
/// Exists so the create and edit commands share one set of rules. Two copies would drift, and the
/// copy that drifted would be the one letting a 300-character name reach a <c>nvarchar(200)</c>
/// column — a 500 the counter cannot act on, instead of a field error it can.
/// </remarks>
internal interface ICounterpartyCardFields : ICounterpartyIdentityFields
{
    CounterpartyType Type { get; }
    CounterpartyRole Role { get; }
    string? PhoneNumber { get; }
    string? Email { get; }
    string? Notes { get; }
}

/// <summary>The part of a card that says who it is — written by the card's own commands and by an identification.</summary>
internal interface ICounterpartyIdentityFields
{
    string FullName { get; }
    string? NationalId { get; }
    string? TaxNumber { get; }
    string? TaxOffice { get; }
    string? Address { get; }
    string? City { get; }
}

internal static class CounterpartyCardRules
{
    /// <summary>Applies the shared card rules. Lengths mirror <c>CounterpartyConfiguration</c> exactly.</summary>
    public static void ApplyCounterpartyCardRules<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : ICounterpartyCardFields
    {
        validator.ApplyCounterpartyIdentityRules(localizer);

        validator.RuleFor(x => x.Type).IsInEnum().WithName(localizer["PropertyName.Type"]);

        // Who may set which role is the handler's to say (CounterpartyAccess.MayAssign) — it is a matter of
        // who is asking, which a validator does not know.
        validator.RuleFor(x => x.Role).IsInEnum().WithName(localizer["PropertyName.CounterpartyRole"]);

        // Validity, not length: E.164 is at most sixteen characters, and "is this a real number
        // anywhere" is the rule that actually matters. A foreign number carries its own + country
        // code — the message says so, because a London number typed as 07911… reads as Turkish.
        validator
            .RuleFor(x => x.PhoneNumber)
            .Must(phone => CounterpartyPhoneNumber.TryNormalize(phone, out _))
            .When(x => !string.IsNullOrWhiteSpace(x.PhoneNumber))
            .WithMessage(localizer["Validation.PhoneNumber.Invalid"])
            .WithName(localizer["PropertyName.PhoneNumber"]);

        validator
            .RuleFor(x => x.Email)
            .EmailAddress()
            .MaximumLength(256)
            .When(x => !string.IsNullOrWhiteSpace(x.Email))
            .WithName(localizer["PropertyName.Email"]);

        validator.RuleFor(x => x.Notes).MaximumLength(2000).WithName(localizer["PropertyName.Notes"]);
    }

    /// <summary>The rules of the identity fields. Lengths mirror <c>CounterpartyConfiguration</c> exactly.</summary>
    public static void ApplyCounterpartyIdentityRules<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : ICounterpartyIdentityFields
    {
        validator.RuleFor(x => x.FullName).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.FullName"]);

        // TC Kimlik No is exactly eleven digits. A foreign customer leaves it blank — a passport
        // number belongs in the notes, not in a column the invoice layer will read as a TCKN.
        validator
            .RuleFor(x => x.NationalId)
            .Matches("^[0-9]{11}$")
            .When(x => !string.IsNullOrWhiteSpace(x.NationalId))
            .WithName(localizer["PropertyName.NationalId"]);

        validator.RuleFor(x => x.TaxNumber).MaximumLength(20).WithName(localizer["PropertyName.TaxNumber"]);
        validator.RuleFor(x => x.TaxOffice).MaximumLength(100).WithName(localizer["PropertyName.TaxOffice"]);
        validator.RuleFor(x => x.Address).MaximumLength(500).WithName(localizer["PropertyName.Address"]);
        validator.RuleFor(x => x.City).MaximumLength(100).WithName(localizer["PropertyName.City"]);
    }
}
