namespace KuyumSmart.Application.Marketplace.Invoicing.RefreshOrderInvoice;

public sealed class RefreshOrderInvoiceCommandValidator : AbstractValidator<RefreshOrderInvoiceCommand>
{
    public RefreshOrderInvoiceCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).NotEmpty().MaximumLength(64).WithName(localizer["PropertyName.OrderId"]);
    }
}
