using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.BankAccounts.SaveBankAccount;

public class SaveBankAccountCommandValidator : AbstractValidator<SaveBankAccountCommand>
{
    /// <summary>The longest IBAN anywhere, and Turkey's own length once spaces are stripped.</summary>
    private const int MaxIbanLength = 34;

    public SaveBankAccountCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithName(localizer["PropertyName.Name"]);

        RuleFor(x => x.Iban)
            .MaximumLength(MaxIbanLength)
            .When(x => !string.IsNullOrWhiteSpace(x.Iban))
            .WithName(localizer["PropertyName.Iban"]);

        // An opening says what the account is denominated in; an edit may not, because the handler
        // would drop it. Refused rather than ignored, so nothing goes missing quietly.
        RuleFor(x => x.Currency)
            .NotNull()
            .When(x => x.Id is null)
            .WithName(localizer["PropertyName.Currency"]);

        RuleFor(x => x.Currency)
            .Null()
            .When(x => x.Id is not null)
            .WithMessage(localizer["Vault.CurrencyIsSetWhenOpened"])
            .WithName(localizer["PropertyName.Currency"]);

        // A metal unit is not a bank account. Nobody's Garanti account is denominated in has grams.
        RuleFor(x => x.Currency)
            .Must(unit => unit!.Value.IsCurrency())
            .When(x => x.Currency is not null)
            .WithName(localizer["PropertyName.Currency"]);

        // And it has to be a money the shop can price in fine gold, because an account is a holding
        // now: everything arriving in it is sealed in has, and a sterling arrival cannot be — the
        // drawer already refuses one as ArrivalNotCosted, at the far end of a transaction, over a
        // currency the admin chose in a field still on screen. Answered here so the message points at
        // the box, which is the same trade `VaultErrors.CurrencyNotPriceable` was written for.
        RuleFor(x => x.Currency)
            .Must(unit => unit!.Value.CanBeSealedInHas())
            .WithMessage(localizer["Vault.CurrencyNotPriceable"])
            .When(x => x.Currency is { } unit && unit.IsCurrency())
            .WithName(localizer["PropertyName.Currency"]);
    }
}
