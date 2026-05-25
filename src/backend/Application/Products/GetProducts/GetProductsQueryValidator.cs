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

        RuleFor(x => x.ProductCode)
            .MinimumLength(2)
            .WithMessage(localizer.Format("Validation.Code.MinLength", 2))
            .When(x => !string.IsNullOrWhiteSpace(x.ProductCode))
            .MaximumLength(20)
            .WithMessage(localizer.Format("Validation.Code.MaxLength", 20))
            .When(x => !string.IsNullOrWhiteSpace(x.ProductCode))
            .WithName(localizer["PropertyName.Code"]);

        RuleFor(x => x.ProductName)
            .MaximumLength(200)
            .WithMessage(localizer.Format("Validation.ProductName.MaxLength", 200))
            .When(x => !string.IsNullOrWhiteSpace(x.ProductName))
            .WithName(localizer["PropertyName.ProductName"]);

        RuleFor(x => x.SoldPriceMin)
            .LessThanOrEqualTo(9_999_999.99m)
            .WithMessage(localizer.Format("Validation.SoldPrice.Max", 9_999_999.99m))
            .When(x => x.SoldPriceMin.HasValue)
            .WithName(localizer["PropertyName.SoldPrice"]);

        RuleFor(x => x.SoldPriceMax)
            .LessThanOrEqualTo(9_999_999.99m)
            .WithMessage(localizer.Format("Validation.SoldPrice.Max", 9_999_999.99m))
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
