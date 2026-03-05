namespace KuyumSmart.Application.Tenants.UpdateCurrency;

public class UpdateTenantCurrencyCommandValidator : AbstractValidator<UpdateTenantCurrencyCommand>
{
    public UpdateTenantCurrencyCommandValidator()
    {
        RuleFor(x => x.Currency).IsInEnum();
    }
}
