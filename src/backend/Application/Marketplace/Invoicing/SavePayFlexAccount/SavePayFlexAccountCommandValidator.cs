namespace KuyumSmart.Application.Marketplace.Invoicing.SavePayFlexAccount;

public sealed class SavePayFlexAccountCommandValidator : AbstractValidator<SavePayFlexAccountCommand>
{
    public SavePayFlexAccountCommandValidator(ILocalizer localizer)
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

        RuleFor(x => x.EArchivePrefix)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Matches(@"^\s*[A-Za-z0-9]{3}\s*$")
            .WithMessage(localizer["Validation.Invoicing.Prefix.Invalid"])
            .WithName(localizer["PropertyName.EArchivePrefix"]);

        RuleFor(x => x.EInvoicePrefix)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Matches(@"^\s*[A-Za-z0-9]{3}\s*$")
            .WithMessage(localizer["Validation.Invoicing.Prefix.Invalid"])
            .WithName(localizer["PropertyName.EInvoicePrefix"]);

        RuleFor(x => x.SenderAlias).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.SenderAlias"]);
    }

    /// <summary>The value as the handler uses it, trimmed: the line break a paste brings along is not part of it.</summary>
    private static bool BeVisibleAscii(string value) => value.Trim().All(c => c is >= '\x20' and <= '\x7E');
}
