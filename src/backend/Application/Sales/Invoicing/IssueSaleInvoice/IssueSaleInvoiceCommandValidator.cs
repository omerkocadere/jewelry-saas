using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;

namespace KuyumSmart.Application.Sales.Invoicing.IssueSaleInvoice;

public sealed class IssueSaleInvoiceCommandValidator : AbstractValidator<IssueSaleInvoiceCommand>
{
    public IssueSaleInvoiceCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Id).GreaterThan(0);

        RuleFor(x => x.Mode).IsInEnum().WithName(localizer["PropertyName.InvoicingMode"]);

        RuleFor(x => x.LaborSharePercent).LaborShare(localizer);

        RuleFor(x => x.VatPercent).VatRate(localizer);
    }
}
