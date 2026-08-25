namespace KuyumSmart.Application.CustomerTags.UpdateCustomerTag;

public class UpdateCustomerTagCommandValidator : AbstractValidator<UpdateCustomerTagCommand>
{
    public UpdateCustomerTagCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.Name"]);
        RuleFor(x => x.Color).MaximumLength(30).WithName(localizer["PropertyName.Color"]);
    }
}
