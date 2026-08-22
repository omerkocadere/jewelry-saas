namespace KuyumSmart.Application.CustomerTags.CreateCustomerTag;

public class CreateCustomerTagCommandValidator : AbstractValidator<CreateCustomerTagCommand>
{
    public CreateCustomerTagCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.Name"]);
        RuleFor(x => x.Color).MaximumLength(30).WithName(localizer["PropertyName.Color"]);
    }
}
