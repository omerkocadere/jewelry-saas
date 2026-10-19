using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.DeferOrderInvoice;

public sealed class DeferOrderInvoiceCommandValidator : AbstractValidator<DeferOrderInvoiceCommand>
{
    public DeferOrderInvoiceCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
    }
}
