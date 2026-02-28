namespace KuyumSmart.Application.Stores.UpdateStore;

public class UpdateStoreCommandValidator : AbstractValidator<UpdateStoreCommand>
{
    public UpdateStoreCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.Id)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Store.Id.Invalid"])
            .WithName(localizer["PropertyName.Id"]);

        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.Name"]);

        RuleFor(x => x.Description).MaximumLength(1000).WithName(localizer["PropertyName.Description"]);
    }
}
