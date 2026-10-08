namespace KuyumSmart.Application.CounterpartyTags.CreateCounterpartyTag;

public class CreateCounterpartyTagCommandValidator : AbstractValidator<CreateCounterpartyTagCommand>
{
    public CreateCounterpartyTagCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.Name"]);
        RuleFor(x => x.Color).MaximumLength(30).WithName(localizer["PropertyName.Color"]);
    }
}
