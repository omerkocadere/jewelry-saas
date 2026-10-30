using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;

public sealed class GetTrackedOrdersQueryValidator : AbstractValidator<GetTrackedOrdersQuery>
{
    public GetTrackedOrdersQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        // The widest place the term is looked for: the letters written on a piece.
        this.ApplySearchTermRule(TrackedOrderLine.SearchKeyMaxLength, localizer);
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
