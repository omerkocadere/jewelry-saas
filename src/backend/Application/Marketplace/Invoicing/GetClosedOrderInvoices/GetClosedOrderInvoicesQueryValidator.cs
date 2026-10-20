using KuyumSmart.Application.Marketplace.Invoicing.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetClosedOrderInvoices;

public sealed class GetClosedOrderInvoicesQueryValidator : AbstractValidator<GetClosedOrderInvoicesQuery>
{
    public GetClosedOrderInvoicesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);

        // A kind the enum does not hold matches nothing, and an empty list would read as "none" rather than "asked wrongly".
        RuleFor(x => x.Closure)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .WithName(localizer["PropertyName.Closure"]);

        this.ApplySearchTermRule(OrderInvoiceListFilters.SearchMaxLength, localizer);
    }
}
