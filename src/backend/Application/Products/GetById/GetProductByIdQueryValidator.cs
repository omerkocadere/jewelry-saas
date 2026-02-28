namespace KuyumSmart.Application.Products.GetById;

public class GetProductByIdQueryValidator : AbstractValidator<GetProductByIdQuery>
{
    public GetProductByIdQueryValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.Id)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Product.Id.Invalid"])
            .WithName(localizer["PropertyName.Id"]);
    }
}
