namespace KuyumSmart.Application.Marketplace.Invoicing.IssueOrderInvoice;

public sealed class IssueOrderInvoiceCommandValidator : AbstractValidator<IssueOrderInvoiceCommand>
{
    public IssueOrderInvoiceCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).NotEmpty().MaximumLength(64).WithName(localizer["PropertyName.OrderId"]);
    }
}
