using KuyumSmart.Application.Invoicing.Common;

namespace KuyumSmart.Application.Invoicing.UpdateSettings;

/// <summary>The rule and the seller as an invoice can carry them.</summary>
/// <remarks>
/// <para>The share, when given, is strictly between 0 and 100: at 0 there is no workmanship to charge VAT on, at 100 no
/// gold — neither is a jeweler's invoice. Every seller field but the phone, the e-mail and the web address is printed on
/// every invoice and required by PayFlex.</para>
/// <para><b>What only an online order's invoice needs may be left empty</b> — the share, the item name, the web address, the carrier:
/// a shop that only sells over the counter has no site and ships nothing. Whether the shop's online orders can be
/// invoiced is <c>InvoicingSettings.CanIssue</c>'s to say, which every issue asks; what is given here has only to be
/// well-formed.</para>
/// </remarks>
public sealed class UpdateInvoicingSettingsCommandValidator : AbstractValidator<UpdateInvoicingSettingsCommand>
{
    public UpdateInvoicingSettingsCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.LaborSharePercent)
            .ExclusiveBetween(0m, 100m)
            .PrecisionScale(5, 2, ignoreTrailingZeros: true)
            .When(x => x.LaborSharePercent is not null)
            .WithName(localizer["PropertyName.LaborSharePercent"]);

        // May be empty — a shop with no online orders names nothing — but never longer than an invoice line holds.
        RuleFor(x => x.OnlineItemName).NotNull().MaximumLength(100).WithName(localizer["PropertyName.OnlineItemName"]);

        RuleFor(x => x.Seller).NotNull().SetValidator(new SellerValidator(localizer));

        RuleFor(x => x.Carrier).NotNull().SetValidator(new CarrierValidator(localizer));
    }

    /// <summary>A VKN (10 digits) or a TCKN (11) — the seller's and the carrier's alike.</summary>
    private static void TaxNumber<T>(IRuleBuilderInitial<T, string?> rule, ILocalizer localizer, string propertyName) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Matches(@"^\s*(\d{10}|\d{11})\s*$")
            .WithMessage(localizer["Validation.Invoicing.TaxNumber.Invalid"])
            .WithName(localizer[propertyName]);

    private sealed class CarrierValidator : AbstractValidator<Common.InvoiceCarrierDto>
    {
        public CarrierValidator(ILocalizer localizer)
        {
            // No carrier at all is a shop that ships nothing; half of one is a mistake.
            When(
                carrier => !string.IsNullOrWhiteSpace(carrier.Title) || !string.IsNullOrWhiteSpace(carrier.TaxNumber),
                () =>
                {
                    RuleFor(x => x.Title).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.CarrierTitle"]);

                    TaxNumber(RuleFor(x => x.TaxNumber), localizer, "PropertyName.CarrierTaxNumber");
                }
            );
        }
    }

    private sealed class SellerValidator : AbstractValidator<Common.InvoiceSellerDto>
    {
        public SellerValidator(ILocalizer localizer)
        {
            RuleFor(x => x.Title).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.SellerTitle"]);

            TaxNumber(RuleFor(x => x.TaxNumber), localizer, "PropertyName.TaxNumber");

            RuleFor(x => x.TaxOffice).NotEmpty().MaximumLength(100).WithName(localizer["PropertyName.TaxOffice"]);
            RuleFor(x => x.AddressLine).NotEmpty().MaximumLength(300).WithName(localizer["PropertyName.Address"]);
            RuleFor(x => x.District).NotEmpty().MaximumLength(100).WithName(localizer["PropertyName.District"]);
            RuleFor(x => x.City).NotEmpty().MaximumLength(100).WithName(localizer["PropertyName.City"]);
            RuleFor(x => x.Phone).MaximumLength(30).WithName(localizer["PropertyName.Phone"]);

            RuleFor(x => x.Email)
                .MaximumLength(200)
                .EmailAddress()
                .When(x => !string.IsNullOrWhiteSpace(x.Email))
                .WithName(localizer["PropertyName.Email"]);

            RuleFor(x => x.WebAddress)
                .Cascade(CascadeMode.Stop)
                .MaximumLength(300)
                .Must(BeAWebAddress)
                .WithMessage(localizer["Validation.Invoicing.WebAddress.Invalid"])
                .When(x => !string.IsNullOrWhiteSpace(x.WebAddress))
                .WithName(localizer["PropertyName.WebAddress"]);
        }

        // Judged as it will be stored: a pasted https:// is dropped, so what is left must be a host with a dot.
        private static bool BeAWebAddress(string? value) =>
            InvoiceSellerDto.BareWebAddress(value) is { Length: > 0 } bare
            && !bare.Any(char.IsWhiteSpace)
            && Uri.TryCreate($"https://{bare}", UriKind.Absolute, out var uri)
            && uri.Host.Contains('.');
    }
}
