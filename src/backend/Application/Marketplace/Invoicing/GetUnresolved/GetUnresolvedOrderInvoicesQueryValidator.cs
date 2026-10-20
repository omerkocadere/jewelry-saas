using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetUnresolved;

public sealed class GetUnresolvedOrderInvoicesQueryValidator : AbstractValidator<GetUnresolvedOrderInvoicesQuery>
{
    public GetUnresolvedOrderInvoicesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);

        // The list holds the two statuses of an order left without an invoice; any other matches nothing, and an empty
        // list would read as "none" rather than "asked wrongly".
        RuleFor(x => x.Status)
            .Must(status => status is InvoiceStatus.Failed or InvoiceStatus.Unissuable)
            .When(x => x.Status.HasValue)
            .WithMessage(localizer["Validation.Invoicing.Status.UnresolvedOnly"])
            .WithName(localizer["PropertyName.Status"]);

        this.ApplySearchTermRule(OrderInvoiceListFilters.SearchMaxLength, localizer);
    }
}
