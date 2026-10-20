using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoiceFile;

public sealed class PreviewOrderInvoiceFileQueryValidator : AbstractValidator<PreviewOrderInvoiceFileQuery>
{
    public PreviewOrderInvoiceFileQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
        RuleFor(x => x.LaborSharePercent).OrderLaborShare(localizer);
    }
}
