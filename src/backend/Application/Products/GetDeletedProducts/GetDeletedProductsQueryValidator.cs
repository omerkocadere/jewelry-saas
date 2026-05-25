namespace KuyumSmart.Application.Products.GetDeletedProducts;

public class GetDeletedProductsQueryValidator : AbstractValidator<GetDeletedProductsQuery>
{
    public GetDeletedProductsQueryValidator(ILocalizer localizer)
    {
        // SearchTerm: min 2 chars (avoid noise), max 20 (matches Code column DB constraint)
        RuleFor(x => x.SearchTerm)
            .MinimumLength(2)
            .MaximumLength(20)
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .WithName(localizer["PropertyName.SearchTerm"]);
    }
}
