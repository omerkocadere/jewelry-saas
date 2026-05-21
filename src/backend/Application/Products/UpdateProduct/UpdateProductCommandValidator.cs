using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Products.UpdateProduct;

public sealed class UpdateProductCommandValidator : ProductCommandValidatorBase<UpdateProductCommand>
{
    public UpdateProductCommandValidator(IOptions<ImageOptions> imageOptions, ILocalizer localizer)
        : base(imageOptions.Value, localizer)
    {
        var options = imageOptions.Value;

        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);

        When(
            x => !x.RegenerateCode,
            () => RuleFor(x => x.Code).NotEmpty().MaximumLength(20).WithName(localizer["PropertyName.Code"])
        );

        var imageValidator = new ProductImageFileValidator(options, localizer);

        RuleFor(x => x.NewImages)
            .Must(images => images == null || images.Count <= options.MaxImageCount)
            .WithMessage(localizer.Format("Validation.Product.Images.MaxCount", options.MaxImageCount))
            .WithName(localizer["PropertyName.NewImages"]);

        // Total image count (existing kept + new uploaded) must not exceed the limit.
        RuleFor(x => x)
            .Must(cmd =>
            {
                if (cmd.ImageOrder is null || cmd.NewImages is null)
                    return true;

                var existingCount = cmd.ImageOrder.Count(item =>
                    item.StartsWith(ImageOrderFormat.ExistingPrefix, StringComparison.Ordinal)
                );

                return existingCount + cmd.NewImages.Count <= options.MaxImageCount;
            })
            .WithMessage(localizer.Format("Validation.Product.Images.TotalMaxCount", options.MaxImageCount));

        RuleForEach(x => x.NewImages).SetValidator(imageValidator);
    }
}
