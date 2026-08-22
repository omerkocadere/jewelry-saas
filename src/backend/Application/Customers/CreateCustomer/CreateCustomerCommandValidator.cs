using KuyumSmart.Application.Customers.Common;

namespace KuyumSmart.Application.Customers.CreateCustomer;

public class CreateCustomerCommandValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerCommandValidator(ILocalizer localizer)
    {
        this.ApplyCustomerCardRules(localizer);
    }
}
