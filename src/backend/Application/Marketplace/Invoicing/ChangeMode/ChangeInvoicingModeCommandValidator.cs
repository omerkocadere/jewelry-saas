namespace KuyumSmart.Application.Marketplace.Invoicing.ChangeMode;

public sealed class ChangeInvoicingModeCommandValidator : AbstractValidator<ChangeInvoicingModeCommand>
{
    public ChangeInvoicingModeCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Mode).IsInEnum().WithName(localizer["PropertyName.InvoicingMode"]);
    }
}
