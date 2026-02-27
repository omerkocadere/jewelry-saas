namespace KuyumSmart.Application.Products.GetById;

public class GetProductByIdQueryValidator : AbstractValidator<GetProductByIdQuery>
{
    public GetProductByIdQueryValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.Id)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.Product.Id.Invalid"])
            .WithName(_ => localizer["PropertyName.Id"]);
    }
}
