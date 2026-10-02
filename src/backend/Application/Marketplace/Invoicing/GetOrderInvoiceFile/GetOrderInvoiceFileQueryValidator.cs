using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetOrderInvoiceFile;

public sealed class GetOrderInvoiceFileQueryValidator : AbstractValidator<GetOrderInvoiceFileQuery>
{
    public GetOrderInvoiceFileQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
    }
}
