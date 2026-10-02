namespace KuyumSmart.Application.Marketplace.Invoicing.MarkInvoicedElsewhere;

public sealed class MarkOrderInvoicedElsewhereCommandValidator : AbstractValidator<MarkOrderInvoicedElsewhereCommand>
{
    public MarkOrderInvoicedElsewhereCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).NotEmpty().MaximumLength(64).WithName(localizer["PropertyName.OrderId"]);
    }
}
