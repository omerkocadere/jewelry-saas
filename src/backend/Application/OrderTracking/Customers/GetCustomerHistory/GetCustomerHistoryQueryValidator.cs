using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetCustomerHistory;

public sealed class GetCustomerHistoryQueryValidator : AbstractValidator<GetCustomerHistoryQuery>
{
    public GetCustomerHistoryQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(TrackedOrder.NameMaxLength)
            .WithName(localizer["PropertyName.CustomerName"]);
        RuleFor(x => x.Phone)
            .NotEmpty()
            .MaximumLength(TrackedOrder.PhoneMaxLength)
            .WithName(localizer["PropertyName.Phone"]);
    }
}
