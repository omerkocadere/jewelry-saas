namespace KuyumSmart.Application.Stores.CreateStore;

public class CreateStoreCommandValidator : AbstractValidator<CreateStoreCommand>
{
    public CreateStoreCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithName(_ => localizer["PropertyName.Name"]);

        RuleFor(x => x.Description).MaximumLength(1000).WithName(_ => localizer["PropertyName.Description"]);
    }
}
