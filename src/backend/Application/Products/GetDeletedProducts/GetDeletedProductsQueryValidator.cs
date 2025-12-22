namespace KuyumSmart.Application.Products.GetDeletedProducts;

public class GetDeletedProductsQueryValidator : AbstractValidator<GetDeletedProductsQuery>
{
    public GetDeletedProductsQueryValidator()
    {
        // SearchTerm minimum length validation
        RuleFor(x => x.SearchTerm)
            .MinimumLength(2)
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .WithMessage("Arama terimi en az 2 karakter olmalıdır");
    }
}
