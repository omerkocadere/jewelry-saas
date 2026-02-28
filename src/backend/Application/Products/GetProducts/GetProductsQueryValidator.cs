namespace KuyumSmart.Application.Products.GetProducts;

public class GetProductsQueryValidator : AbstractValidator<GetProductsQuery>
{
    public GetProductsQueryValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.PageNumber)
            .GreaterThan(0)
            .When(x => x.PageNumber.HasValue)
            .WithMessage(localizer["Validation.PageNumber.Invalid"])
            .WithName(localizer["PropertyName.PageNumber"]);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .When(x => x.PageSize.HasValue)
            .WithMessage(localizer.Format("Validation.PageSize.Range", 1, 100))
            .WithName(localizer["PropertyName.PageSize"]);

        RuleFor(x => x.SearchTerm)
            .MinimumLength(2)
            .WithMessage(localizer.Format("Validation.SearchTerm.MinLength", 2))
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .MaximumLength(100)
            .WithMessage(localizer.Format("Validation.SearchTerm.MaxLength", 100))
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .WithName(localizer["PropertyName.SearchTerm"]);

        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .When(x => x.CategoryId.HasValue)
            .WithMessage(localizer["Validation.CategoryId.Invalid"])
            .WithName(localizer["PropertyName.CategoryId"]);
    }
}
