using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;

public sealed class GetOrderCustomersQueryValidator : AbstractValidator<GetOrderCustomersQuery>
{
    public GetOrderCustomersQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplySearchTermRule(TrackedOrder.NameMaxLength, localizer);
    }
}
