namespace KuyumSmart.Application.Marketplace.Invoicing.UpdateSettings;

/// <summary>The rule and the seller as an invoice can carry them.</summary>
/// <remarks>
/// The share is strictly between 0 and 100: at 0 there is no workmanship to charge VAT on, at 100 no gold — neither is a
/// jeweler's invoice. Every seller field but the phone and e-mail is printed on the invoice and required by PayFlex; the
/// web address is the one an e-Arşiv internet sale must name.
/// </remarks>
public sealed class UpdateInvoicingSettingsCommandValidator : AbstractValidator<UpdateInvoicingSettingsCommand>
{
    public UpdateInvoicingSettingsCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.LaborSharePercent)
            .ExclusiveBetween(0m, 100m)
            .PrecisionScale(5, 2, ignoreTrailingZeros: true)
            .WithName(localizer["PropertyName.LaborSharePercent"]);

        RuleFor(x => x.Seller).NotNull().SetValidator(new SellerValidator(localizer));

        RuleFor(x => x.Carrier).NotNull().SetValidator(new CarrierValidator(localizer));
    }

    /// <summary>A VKN (10 digits) or a TCKN (11) — the seller's and the carrier's alike.</summary>
    private static void TaxNumber<T>(IRuleBuilderInitial<T, string> rule, ILocalizer localizer, string propertyName) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Matches(@"^\s*(\d{10}|\d{11})\s*$")
            .WithMessage(localizer["Validation.Invoicing.TaxNumber.Invalid"])
            .WithName(localizer[propertyName]);

    private sealed class CarrierValidator : AbstractValidator<Common.InvoiceCarrierDto>
    {
        public CarrierValidator(ILocalizer localizer)
        {
            RuleFor(x => x.Title).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.CarrierTitle"]);

            TaxNumber(RuleFor(x => x.TaxNumber), localizer, "PropertyName.CarrierTaxNumber");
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
                .NotEmpty()
                .MaximumLength(300)
                .Must(BeAWebAddress)
                .WithMessage(localizer["Validation.Invoicing.WebAddress.Invalid"])
                .WithName(localizer["PropertyName.WebAddress"]);
        }

        private static bool BeAWebAddress(string value) =>
            Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            && uri.Scheme is "https" or "http"
            && uri.Host.Contains('.');
    }
}
