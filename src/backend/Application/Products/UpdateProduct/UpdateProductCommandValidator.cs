using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.UpdateProduct;

public class UpdateProductCommandValidator : AbstractValidator<UpdateProductCommand>
{
    private const string EnumInvalidKey = "Validation.Enum.Invalid";

    public UpdateProductCommandValidator(IOptions<ImageOptions> imageOptions, ILocalizer localizer)
    {
        var options = imageOptions.Value;

        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);

        When(
            x => !x.RegenerateCode,
            () =>
            {
                RuleFor(x => x.Code).NotEmpty().MaximumLength(20).WithName(localizer["PropertyName.Code"]);
            }
        );

        RuleFor(x => x.CustomBarcode).MaximumLength(50).WithName(localizer["PropertyName.CustomBarcode"]);

        RuleFor(x => x.PricingMode)
            .IsInEnum()
            .WithMessage(localizer[EnumInvalidKey])
            .WithName(localizer["PropertyName.PricingMode"]);

        RuleFor(x => x.MetalType)
            .IsInEnum()
            .WithMessage(localizer[EnumInvalidKey])
            .WithName(localizer["PropertyName.MetalType"]);

        When(
            x => x.PricingMode == PricingMode.GramBased,
            () =>
            {
                RuleFor(x => x.Purity)
                    .NotNull()
                    .IsInEnum()
                    .WithMessage(localizer["Validation.Purity.Invalid"])
                    .WithName(localizer["PropertyName.Purity"]);

                RuleFor(x => x.GrossWeight).NotNull().GreaterThan(0).WithName(localizer["PropertyName.GrossWeight"]);

                RuleFor(x => x.NetWeight).NotNull().GreaterThan(0).WithName(localizer["PropertyName.NetWeight"]);

                // Cross-field: net weight cannot exceed gross weight
                When(
                    x => x.GrossWeight.HasValue && x.NetWeight.HasValue,
                    () =>
                    {
                        RuleFor(x => x.NetWeight!.Value)
                            .LessThanOrEqualTo(x => x.GrossWeight!.Value)
                            .WithMessage(localizer["Validation.Product.NetWeight.ExceedsGrossWeight"])
                            .WithName(localizer["PropertyName.NetWeight"]);
                    }
                );

                RuleFor(x => x.Workmanship)
                    .NotNull()
                    .GreaterThanOrEqualTo(0m)
                    .LessThanOrEqualTo(0.999m)
                    .WithMessage(localizer["Validation.Product.Workmanship.Range"])
                    .WithName(localizer["PropertyName.Workmanship"]);
            }
        );

        // Cross-field: purity values must be consistent with the selected metal type
        When(
            x => x.PricingMode == PricingMode.GramBased && x.Purity.HasValue,
            () =>
            {
                RuleFor(x => x.Purity!.Value)
                    .Must((cmd, purity) => purity.IsValidFor(cmd.MetalType))
                    .WithMessage(localizer["Validation.Purity.Invalid"])
                    .WithName(localizer["PropertyName.Purity"]);
            }
        );

        When(
            x => x.PricingMode == PricingMode.FixedCost,
            () =>
            {
                RuleFor(x => x.FixedCost).NotNull().GreaterThan(0.01m).WithName(localizer["PropertyName.FixedCost"]);

                RuleFor(x => x.FixedCostCurrency)
                    .NotNull()
                    .IsInEnum()
                    .WithMessage(localizer[EnumInvalidKey])
                    .Must(c => c != DisplayCurrency.None)
                    .WithMessage(localizer["Validation.FixedCostCurrency.Required"])
                    .WithName(localizer["PropertyName.FixedCostCurrency"]);
            }
        );

        RuleFor(x => x.ProfitMargin)
            .GreaterThanOrEqualTo(0m)
            .LessThan(10000m)
            .WithName(localizer["PropertyName.ProfitMargin"]);

        RuleFor(x => x.ProductName).MaximumLength(200).WithName(localizer["PropertyName.ProductName"]);

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);

        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.CategoryId.Required"])
            .WithName(localizer["PropertyName.CategoryId"]);

        RuleFor(x => x.StoreId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.StoreId.Required"])
            .WithName(localizer["PropertyName.StoreId"]);

        RuleFor(x => x.State)
            .IsInEnum()
            .WithMessage(localizer["Validation.Product.State.Invalid"])
            .WithName(localizer["PropertyName.State"]);

        When(
            x => x.State == ProductState.Sold,
            () =>
            {
                RuleFor(x => x.SoldPrice)
                    .NotNull()
                    .WithMessage(localizer["Validation.SoldPrice.Required"])
                    .GreaterThanOrEqualTo(0.01m)
                    .WithMessage(localizer["Validation.SoldPrice.Required"])
                    .WithName(localizer["PropertyName.SoldPrice"]);

                RuleFor(x => x.SoldCurrencyCode)
                    .NotNull()
                    .IsInEnum()
                    .WithMessage(localizer[EnumInvalidKey])
                    .Must(c => c != DisplayCurrency.None)
                    .WithMessage(localizer["Validation.SoldCurrencyCode.Required"])
                    .WithName(localizer["PropertyName.SoldCurrencyCode"]);
            }
        );

        RuleFor(x => x.IsPublic).NotNull().WithName(localizer["PropertyName.IsPublic"]);

        // Image validation (when images provided)
        RuleFor(x => x.NewImages)
            .Must(images => images == null || images.Count <= options.MaxImageCount)
            .WithMessage(localizer.Format("Validation.Product.Images.MaxCount", options.MaxImageCount))
            .WithName(localizer["PropertyName.NewImages"]);

        // CRITICAL: Validate total image count (existing kept + new uploaded)
        RuleFor(x => x)
            .Must(cmd =>
            {
                if (cmd.ImageOrder == null || cmd.NewImages == null)
                    return true;

                // Count existing images to keep
                var existingKeepCount = cmd.ImageOrder.Count(item =>
                    item.StartsWith(ImageOrderFormat.ExistingPrefix, StringComparison.Ordinal)
                );

                // Count new images to add
                var newImageCount = cmd.NewImages.Count;

                // Total must not exceed limit
                return existingKeepCount + newImageCount <= options.MaxImageCount;
            })
            .WithMessage(localizer.Format("Validation.Product.Images.TotalMaxCount", options.MaxImageCount));

        RuleForEach(x => x.NewImages)
            .ChildRules(image =>
            {
                image
                    .RuleFor(f => f.Length)
                    .LessThanOrEqualTo(options.MaxFileSizeBytes)
                    .WithMessage(_ =>
                        localizer.Format("Validation.Product.Image.MaxSize", options.MaxFileSizeBytes / 1024 / 1024)
                    );

                image.RuleFor(f => f.FileName).MaximumLength(255).WithName(localizer["PropertyName.FileName"]);

                image
                    .RuleFor(f => f.FileName)
                    .Must(fileName =>
                    {
                        var extension = Path.GetExtension(fileName).ToLowerInvariant();
                        return options.AllowedExtensions.Contains(extension);
                    })
                    .WithMessage(_ =>
                        localizer.Format(
                            "Validation.Product.Image.InvalidExtension",
                            string.Join(", ", options.AllowedExtensions)
                        )
                    );

                image
                    .RuleFor(f => f.ContentType)
                    .Must(contentType => contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    .WithMessage(localizer["Validation.Product.Image.ContentType.Invalid"]);
            });
    }
}
