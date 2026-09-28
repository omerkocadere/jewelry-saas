namespace KuyumSmart.Application.Tenants.UpdatePriceScreenCurrencies;

/// <summary>Foreign notes go on a screen only over the accepted notice; taking them off needs nothing.</summary>
public class UpdatePriceScreenCurrenciesCommandValidator : AbstractValidator<UpdatePriceScreenCurrenciesCommand>
{
    public UpdatePriceScreenCurrenciesCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.AcceptLegalNotice)
            .Equal(true)
            .When(x => x.Show)
            .WithMessage(localizer["PriceScreen.Currencies.ConsentRequired"]);
    }
}
