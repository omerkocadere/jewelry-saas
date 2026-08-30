using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Products.GetProducts;

public class GetProductsQueryValidator : AbstractValidator<GetProductsQuery>
{
    public GetProductsQueryValidator(ILocalizer localizer)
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

        // One `When` for the chain: FluentValidation applies a condition to every validator defined
        // before it unless told otherwise.
        RuleFor(x => x.ProductCode)
            .ProductCodeFilter(localizer)
            .When(x => !string.IsNullOrWhiteSpace(x.ProductCode));

        RuleFor(x => x.ProductName)
            .MaximumLength(200)
            .WithMessage(localizer.Format("Validation.ProductName.MaxLength", 200))
            .When(x => !string.IsNullOrWhiteSpace(x.ProductName))
            .WithName(localizer["PropertyName.ProductName"]);

        RuleFor(x => x.SoldPriceMin)
            .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
            .WithMessage(localizer.Format("Validation.SoldPrice.Max", ValidationLimits.MaxTypedAmount))
            .When(x => x.SoldPriceMin.HasValue)
            .WithName(localizer["PropertyName.SoldPrice"]);

        RuleFor(x => x.SoldPriceMax)
            .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
            .WithMessage(localizer.Format("Validation.SoldPrice.Max", ValidationLimits.MaxTypedAmount))
            .When(x => x.SoldPriceMax.HasValue)
            .WithName(localizer["PropertyName.SoldPrice"]);

        RuleFor(x => x.MeasurementValue)
            .InclusiveBetween(0m, 999.99m)
            .WithMessage(localizer["Validation.Product.MeasurementValue.Range"])
            .When(x => x.MeasurementValue.HasValue)
            .WithName(localizer["PropertyName.MeasurementValue"]);

        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .When(x => x.CategoryId.HasValue)
            .WithMessage(localizer["Validation.CategoryId.Invalid"])
            .WithName(localizer["PropertyName.CategoryId"]);
    }
}
