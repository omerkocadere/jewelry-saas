namespace KuyumSmart.Application.TenantInvoicing.SavePayFlexAccount;

public sealed class SaveTenantPayFlexAccountCommandValidator : AbstractValidator<SaveTenantPayFlexAccountCommand>
{
    public SaveTenantPayFlexAccountCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Environment).IsInEnum().WithName(localizer["PropertyName.PayFlexEnvironment"]);

        RuleFor(x => x.InstitutionId).GreaterThan(0).WithName(localizer["PropertyName.PayFlexInstitutionId"]);

        // Visible ASCII, as PayFlex writes its user names and passwords: anything else was mangled on its way here — and
        // it keeps the stored ciphertext inside its column. Stop: an empty value has no characters to check.
        RuleFor(x => x.Username)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(100)
            .Must(BeVisibleAscii)
            .WithMessage(localizer["Validation.Invoicing.Credential.NotAscii"])
            .WithName(localizer["PropertyName.PayFlexUsername"]);

        RuleFor(x => x.Password)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(200)
            .Must(BeVisibleAscii)
            .WithMessage(localizer["Validation.Invoicing.Credential.NotAscii"])
            .WithName(localizer["PropertyName.PayFlexPassword"]);

        // Either e-Arşiv prefix may be left empty — a shop that only sells one way has only one — but not both: said on
        // the counter's, the one a shop is likelier to have, when neither is given.
        RuleFor(x => x.OnlineEArchivePrefix)
            .Matches(PrefixPattern)
            .When(x => !string.IsNullOrWhiteSpace(x.OnlineEArchivePrefix))
            .WithMessage(localizer["Validation.Invoicing.Prefix.Invalid"])
            .WithName(localizer["PropertyName.OnlineEArchivePrefix"]);

        RuleFor(x => x.CounterEArchivePrefix)
            .Matches(PrefixPattern)
            .When(x => !string.IsNullOrWhiteSpace(x.CounterEArchivePrefix))
            .WithMessage(localizer["Validation.Invoicing.Prefix.Invalid"])
            .WithName(localizer["PropertyName.CounterEArchivePrefix"]);

        RuleFor(x => x.CounterEArchivePrefix)
            .Must((account, _) => !string.IsNullOrWhiteSpace(account.OnlineEArchivePrefix) || !string.IsNullOrWhiteSpace(account.CounterEArchivePrefix))
            .WithMessage(localizer["Validation.Invoicing.Prefix.OneEArchiveRequired"]);

        RuleFor(x => x.EInvoicePrefix)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Matches(PrefixPattern)
            .WithMessage(localizer["Validation.Invoicing.Prefix.Invalid"])
            .WithName(localizer["PropertyName.EInvoicePrefix"]);

        RuleFor(x => x.SenderAlias).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.SenderAlias"]);
    }

    /// <summary>Three letters or digits, with whatever space a paste put around them.</summary>
    private const string PrefixPattern = @"^\s*[A-Za-z0-9]{3}\s*$";

    /// <summary>The value as the handler uses it, trimmed: the line break a paste brings along is not part of it.</summary>
    private static bool BeVisibleAscii(string value) => value.Trim().All(c => c is >= '\x20' and <= '\x7E');
}
