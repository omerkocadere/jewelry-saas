using KuyumSmart.Application.Customers.Common;

namespace KuyumSmart.Application.Customers.UpdateCustomer;

public class UpdateCustomerCommandValidator : AbstractValidator<UpdateCustomerCommand>
{
    public UpdateCustomerCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);

        this.ApplyCustomerCardRules(localizer);
    }
}
