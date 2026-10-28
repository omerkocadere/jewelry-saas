using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;

public sealed class GetOrderCustomersQueryValidator : AbstractValidator<GetOrderCustomersQuery>
{
    public GetOrderCustomersQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplySearchTermRule(TrackedOrder.NameMaxLength, localizer);
        RuleFor(x => x.Name).MaximumLength(TrackedOrder.NameMaxLength).WithName(localizer["PropertyName.CustomerName"]);
        RuleFor(x => x.Phone).MaximumLength(TrackedOrder.PhoneMaxLength).WithName(localizer["PropertyName.Phone"]);
        RuleFor(x => x.City).MaximumLength(TrackedOrder.PlaceMaxLength).WithName(localizer["PropertyName.City"]);
        RuleFor(x => x.District)
            .MaximumLength(TrackedOrder.PlaceMaxLength)
            .WithName(localizer["PropertyName.District"]);
    }
}
