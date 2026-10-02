using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.RefreshOrderInvoice;

public sealed class RefreshOrderInvoiceCommandValidator : AbstractValidator<RefreshOrderInvoiceCommand>
{
    public RefreshOrderInvoiceCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
    }
}
