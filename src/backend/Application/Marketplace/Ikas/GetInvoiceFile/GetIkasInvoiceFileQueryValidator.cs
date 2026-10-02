using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetInvoiceFile;

public sealed class GetIkasInvoiceFileQueryValidator : AbstractValidator<GetIkasInvoiceFileQuery>
{
    public GetIkasInvoiceFileQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
        RuleFor(x => x.InvoiceId).NotEmpty().MaximumLength(64).WithName(localizer["PropertyName.InvoiceId"]);
    }
}
