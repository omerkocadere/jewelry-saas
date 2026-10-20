using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.UndoInvoicedElsewhere;

public sealed class UndoOrderInvoicedElsewhereCommandValidator : AbstractValidator<UndoOrderInvoicedElsewhereCommand>
{
    public UndoOrderInvoicedElsewhereCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
    }
}
