using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Products.GetDeletedProducts;

public class GetDeletedProductsQueryValidator : AbstractValidator<GetDeletedProductsQuery>
{
    public GetDeletedProductsQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);

        RuleFor(x => x.ProductCode)
            .ProductCodeFilter(localizer)
            .When(x => !string.IsNullOrWhiteSpace(x.ProductCode));
    }
}
