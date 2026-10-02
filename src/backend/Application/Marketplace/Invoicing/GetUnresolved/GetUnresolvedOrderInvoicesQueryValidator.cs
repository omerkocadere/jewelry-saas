namespace KuyumSmart.Application.Marketplace.Invoicing.GetUnresolved;

public sealed class GetUnresolvedOrderInvoicesQueryValidator : AbstractValidator<GetUnresolvedOrderInvoicesQuery>
{
    public GetUnresolvedOrderInvoicesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
    }
}
