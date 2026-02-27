namespace KuyumSmart.Application.Stores.UpdateStore;

public class UpdateStoreCommandValidator : AbstractValidator<UpdateStoreCommand>
{
    public UpdateStoreCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.Id)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.Store.Id.Invalid"])
            .WithName(_ => localizer["PropertyName.Id"]);

        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithName(_ => localizer["PropertyName.Name"]);

        RuleFor(x => x.Description).MaximumLength(1000).WithName(_ => localizer["PropertyName.Description"]);
    }
}
