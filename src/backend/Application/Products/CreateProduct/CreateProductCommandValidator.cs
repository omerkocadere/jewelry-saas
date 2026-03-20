using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Products.CreateProduct;

public class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator(IOptions<ImageOptions> imageOptions, ILocalizer localizer)
    {
        var options = imageOptions.Value;

        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).WithName(localizer["PropertyName.Code"]);

        RuleFor(x => x.Purity)
            .IsInEnum()
            .WithMessage(localizer["Validation.Purity.Invalid"])
            .WithName(localizer["PropertyName.Purity"]);

        RuleFor(x => x.GrossWeight).GreaterThan(0).WithName(localizer["PropertyName.GrossWeight"]);

        RuleFor(x => x.NetWeight).GreaterThan(0).WithName(localizer["PropertyName.NetWeight"]);

        RuleFor(x => x.WorkmanshipRate)
            .Must(rate => rate >= 0m && rate < 100m)
            .WithMessage(localizer["Validation.Product.WorkmanshipRate.Range"])
            .PrecisionScale(5, 3, false)
            .WithName(localizer["PropertyName.WorkmanshipRate"]);

        RuleFor(x => x.ProfitMargin)
            .GreaterThanOrEqualTo(0m)
            .LessThan(10000m)
            .WithName(localizer["PropertyName.ProfitMargin"]);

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

        RuleFor(x => x.IsPublic).NotNull().WithName(localizer["PropertyName.IsPublic"]);

        // Gorsel dogrulama (gorseller saglandiginda)
        RuleFor(x => x.Images)
            .Must(images => images == null || images.Count <= options.MaxImageCount)
            .WithMessage(localizer.Format("Validation.Product.Images.MaxCount", options.MaxImageCount))
            .WithName(localizer["PropertyName.Images"]);

        RuleForEach(x => x.Images)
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
