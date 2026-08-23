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

        // A metal unit is not a bank account. Nobody's Garanti account is denominated in has grams.
        RuleFor(x => x.Currency)
            .Must(unit => unit.IsCurrency())
            .WithName(localizer["PropertyName.Currency"]);
    }
}
