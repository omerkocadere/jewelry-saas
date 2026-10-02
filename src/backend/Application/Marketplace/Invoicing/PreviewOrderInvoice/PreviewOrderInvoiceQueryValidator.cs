using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoice;

public sealed class PreviewOrderInvoiceQueryValidator : AbstractValidator<PreviewOrderInvoiceQuery>
{
    public PreviewOrderInvoiceQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
    }
}
