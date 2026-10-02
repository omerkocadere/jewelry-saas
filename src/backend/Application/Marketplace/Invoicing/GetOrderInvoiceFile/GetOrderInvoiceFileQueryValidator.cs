namespace KuyumSmart.Application.Marketplace.Invoicing.GetOrderInvoiceFile;

public sealed class GetOrderInvoiceFileQueryValidator : AbstractValidator<GetOrderInvoiceFileQuery>
{
    public GetOrderInvoiceFileQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).NotEmpty().MaximumLength(64).WithName(localizer["PropertyName.OrderId"]);
    }
}
