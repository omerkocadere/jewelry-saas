namespace KuyumSmart.Application.TenantInvoicing.ChangeMode;

public sealed class ChangeTenantInvoicingModeCommandValidator : AbstractValidator<ChangeTenantInvoicingModeCommand>
{
    public ChangeTenantInvoicingModeCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Mode).IsInEnum().WithName(localizer["PropertyName.InvoicingMode"]);
    }
}
