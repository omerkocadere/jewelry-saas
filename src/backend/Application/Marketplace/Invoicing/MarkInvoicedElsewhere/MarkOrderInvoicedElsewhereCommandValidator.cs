using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.MarkInvoicedElsewhere;

public sealed class MarkOrderInvoicedElsewhereCommandValidator : AbstractValidator<MarkOrderInvoicedElsewhereCommand>
{
    public MarkOrderInvoicedElsewhereCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
    }
}
