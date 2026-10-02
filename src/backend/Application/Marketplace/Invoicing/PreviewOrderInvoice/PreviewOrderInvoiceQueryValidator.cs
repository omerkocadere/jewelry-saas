namespace KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoice;

public sealed class PreviewOrderInvoiceQueryValidator : AbstractValidator<PreviewOrderInvoiceQuery>
{
    public PreviewOrderInvoiceQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).NotEmpty().MaximumLength(64).WithName(localizer["PropertyName.OrderId"]);
    }
}
