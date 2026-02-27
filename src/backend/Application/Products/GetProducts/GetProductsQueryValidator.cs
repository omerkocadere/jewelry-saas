namespace KuyumSmart.Application.Products.GetProducts;

public class GetProductsQueryValidator : AbstractValidator<GetProductsQuery>
{
    public GetProductsQueryValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.PageNumber)
            .GreaterThan(0)
            .When(x => x.PageNumber.HasValue)
            .WithMessage(_ => localizer["Validation.PageNumber.Invalid"])
            .WithName(_ => localizer["PropertyName.PageNumber"]);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .When(x => x.PageSize.HasValue)
            .WithMessage(_ => localizer.Format("Validation.PageSize.Range", 1, 100))
            .WithName(_ => localizer["PropertyName.PageSize"]);

        RuleFor(x => x.SearchTerm)
            .MinimumLength(2)
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .WithName(_ => localizer["PropertyName.SearchTerm"]);

        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .When(x => x.CategoryId.HasValue)
            .WithMessage(_ => localizer["Validation.CategoryId.Invalid"])
            .WithName(_ => localizer["PropertyName.CategoryId"]);
    }
}
