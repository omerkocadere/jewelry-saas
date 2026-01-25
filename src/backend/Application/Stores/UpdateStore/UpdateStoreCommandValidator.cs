namespace KuyumSmart.Application.Stores.UpdateStore;

public class UpdateStoreCommandValidator : AbstractValidator<UpdateStoreCommand>
{
    public UpdateStoreCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Geçersiz mağaza ID'si.");

        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Mağaza adı gereklidir.")
            .MaximumLength(200)
            .WithMessage("Mağaza adı en fazla 200 karakter olabilir.");

        RuleFor(x => x.Description).MaximumLength(1000).WithMessage("Açıklama en fazla 1000 karakter olabilir.");
    }
}
