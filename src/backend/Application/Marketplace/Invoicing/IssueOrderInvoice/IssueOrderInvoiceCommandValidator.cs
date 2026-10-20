using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.IssueOrderInvoice;

public sealed class IssueOrderInvoiceCommandValidator : AbstractValidator<IssueOrderInvoiceCommand>
{
    public IssueOrderInvoiceCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
        RuleFor(x => x.Mode).IsInEnum().WithName(localizer["PropertyName.InvoicingMode"]);
        RuleFor(x => x.LaborSharePercent).OrderLaborShare(localizer);
    }
}
