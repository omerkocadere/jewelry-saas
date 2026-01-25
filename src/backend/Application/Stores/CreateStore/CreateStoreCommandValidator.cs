namespace KuyumSmart.Application.Stores.CreateStore;

public class CreateStoreCommandValidator : AbstractValidator<CreateStoreCommand>
{
    public CreateStoreCommandValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Mağaza adı gereklidir.")
            .MaximumLength(200)
            .WithMessage("Mağaza adı en fazla 200 karakter olabilir.");

        RuleFor(x => x.Description).MaximumLength(1000).WithMessage("Açıklama en fazla 1000 karakter olabilir.");
    }
}
