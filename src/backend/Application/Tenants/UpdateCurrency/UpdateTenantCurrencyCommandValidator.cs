namespace KuyumSmart.Application.Tenants.UpdateCurrency;

public class UpdateTenantCurrencyCommandValidator : AbstractValidator<UpdateTenantCurrencyCommand>
{
    public UpdateTenantCurrencyCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Currency)
            .IsInEnum()
            .Must(c => c != DisplayCurrency.None)
            .WithMessage(localizer["Validation.FixedCostCurrency.Required"]);
    }
}
