using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;

public sealed class ExportTrackedOrdersQueryValidator : AbstractValidator<ExportTrackedOrdersQuery>
{
    public ExportTrackedOrdersQueryValidator(ILocalizer localizer)
    {
        // The list's term, bounded as the list bounds it.
        RuleFor(x => x.SearchTerm)
            .MaximumLength(TrackedOrderLine.SearchKeyMaxLength)
            .WithMessage(localizer.Format("Validation.SearchTerm.MaxLength", TrackedOrderLine.SearchKeyMaxLength))
            .WithName(localizer["PropertyName.SearchTerm"]);
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);
        this.ApplyDateRangeRules(
            x => x.ShippedFrom,
            x => x.ShippedTo,
            localizer,
            "PropertyName.ShippedFrom",
            "PropertyName.ShippedTo"
        );
    }
}
