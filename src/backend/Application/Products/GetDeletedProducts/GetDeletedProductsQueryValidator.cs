namespace KuyumSmart.Application.Products.GetDeletedProducts;

public class GetDeletedProductsQueryValidator : AbstractValidator<GetDeletedProductsQuery>
{
    public GetDeletedProductsQueryValidator(IValidationLocalizer localizer)
    {
        // SearchTerm minimum length validation
        RuleFor(x => x.SearchTerm)
            .MinimumLength(2)
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .WithName(_ => localizer["PropertyName.SearchTerm"]);
    }
}
