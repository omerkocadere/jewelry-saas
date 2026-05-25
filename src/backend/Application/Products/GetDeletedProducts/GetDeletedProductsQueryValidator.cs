namespace KuyumSmart.Application.Products.GetDeletedProducts;

public class GetDeletedProductsQueryValidator : AbstractValidator<GetDeletedProductsQuery>
{
    public GetDeletedProductsQueryValidator(ILocalizer localizer)
    {
        // ProductCode: min 2 chars (avoid noise), max 20 (matches Code column DB constraint)
        RuleFor(x => x.ProductCode)
            .MinimumLength(2)
            .MaximumLength(20)
            .When(x => !string.IsNullOrWhiteSpace(x.ProductCode))
            .WithName(localizer["PropertyName.Code"]);
    }
}
