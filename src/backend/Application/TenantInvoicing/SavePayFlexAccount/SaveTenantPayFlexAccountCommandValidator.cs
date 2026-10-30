using KuyumSmart.Application.TenantInvoicing.Common;

namespace KuyumSmart.Application.TenantInvoicing.SavePayFlexAccount;

public sealed class SaveTenantPayFlexAccountCommandValidator : AbstractValidator<SaveTenantPayFlexAccountCommand>
{
    public SaveTenantPayFlexAccountCommandValidator(ILocalizer localizer, TenantInvoicingService tenants)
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

        // Which e-Arşiv prefix a tenant cannot do without is its plan's to say. One that sells only over the counter numbers
        // its invoices from the counter's, one that sells only online from the internet-sale one: an account saved
        // without it would number nothing the tenant sells. A tenant that sells both ways may invoice only one of them
        // through PayFlex, and one whose plan names neither has nothing to narrow by — there either may be left out, but
        // not both: said on the counter's, the one a tenant is likelier to have.
        //
        // The form asks the same — a box for each way, and the one-way tenant's marked required — off the same reading
        // (TenantInvoicingDto.SellsAtCounter / SellsOnline). It is asked again here because the form is not the door.
        RuleFor(x => x)
            .CustomAsync(
                async (account, context, cancellationToken) =>
                {
                    var hasCounter = !string.IsNullOrWhiteSpace(account.CounterEArchivePrefix);
                    var hasOnline = !string.IsNullOrWhiteSpace(account.OnlineEArchivePrefix);

                    switch (await tenants.SellingWaysAsync(account.TenantId, cancellationToken))
                    {
                        case { AtCounter: true, Online: false } when !hasCounter:
                            context.AddFailure(
                                nameof(SaveTenantPayFlexAccountCommand.CounterEArchivePrefix),
                                localizer["Validation.Invoicing.Prefix.CounterRequired"]
                            );
                            break;

                        case { AtCounter: false, Online: true } when !hasOnline:
                            context.AddFailure(
                                nameof(SaveTenantPayFlexAccountCommand.OnlineEArchivePrefix),
                                localizer["Validation.Invoicing.Prefix.OnlineRequired"]
                            );
                            break;

                        case var _ when !hasCounter && !hasOnline:
                            context.AddFailure(
                                nameof(SaveTenantPayFlexAccountCommand.CounterEArchivePrefix),
                                localizer["Validation.Invoicing.Prefix.OneEArchiveRequired"]
                            );
                            break;
                    }
                }
            );

        RuleFor(x => x.EInvoicePrefix)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Matches(PrefixPattern)
            .WithMessage(localizer["Validation.Invoicing.Prefix.Invalid"])
            .WithName(localizer["PropertyName.EInvoicePrefix"]);

        RuleFor(x => x.EInvoiceSenderAlias)
            .NotEmpty()
            .MaximumLength(200)
            .WithName(localizer["PropertyName.EInvoiceSenderAlias"]);
        RuleFor(x => x.EArchiveSenderAlias)
            .NotEmpty()
            .MaximumLength(200)
            .WithName(localizer["PropertyName.EArchiveSenderAlias"]);
    }

    /// <summary>Three letters or digits, with whatever space a paste put around them.</summary>
    private const string PrefixPattern = @"^\s*[A-Za-z0-9]{3}\s*$";

    /// <summary>The value as the handler uses it, trimmed: the line break a paste brings along is not part of it.</summary>
    private static bool BeVisibleAscii(string value) => value.Trim().All(c => c is >= '\x20' and <= '\x7E');
}
