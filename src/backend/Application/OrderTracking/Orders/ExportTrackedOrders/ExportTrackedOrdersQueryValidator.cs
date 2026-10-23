namespace KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;

public sealed class ExportTrackedOrdersQueryValidator : AbstractValidator<ExportTrackedOrdersQuery>
{
    public ExportTrackedOrdersQueryValidator(ILocalizer localizer) =>
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);
}
