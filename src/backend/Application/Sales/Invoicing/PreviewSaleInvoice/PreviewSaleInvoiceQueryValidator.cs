using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;

namespace KuyumSmart.Application.Sales.Invoicing.PreviewSaleInvoice;

public sealed class PreviewSaleInvoiceQueryValidator : AbstractValidator<PreviewSaleInvoiceQuery>
{
    public PreviewSaleInvoiceQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Id).GreaterThan(0);

        RuleFor(x => x.LaborSharePercent).LaborShare(localizer);

        RuleFor(x => x.VatPercent).VatRate(localizer);
    }
}
