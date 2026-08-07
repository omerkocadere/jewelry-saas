using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Products.UpdateProduct;

public sealed class UpdateProductCommandValidator : ProductCommandValidatorBase<UpdateProductCommand>
{
    public UpdateProductCommandValidator(IOptions<ImageOptions> imageOptions, ILocalizer localizer)
        : base(imageOptions.Value, localizer)
    {
        var options = imageOptions.Value;

        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);

        // Unlike create, an update cannot leave the code blank unless it is being regenerated —
        // which `ProductCode`'s own NotEmpty covers.
        When(x => !x.RegenerateCode, () => RuleFor(x => x.Code).ProductCode(localizer));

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

        // Uploading new images while deleting all images is contradictory: ApplyImageOrder skips
        // ordering under DeleteAllImages, so the uploaded objects would sit in S3 with no product
        // row — orphaned files plus a silently-dropped image. Reject the combination at the boundary.
        RuleFor(x => x)
            .Must(cmd => !(cmd.DeleteAllImages && cmd.NewImages is { Count: > 0 }))
            .WithMessage(localizer["Validation.Product.Images.DeleteAllWithNew"]);

        // Every uploaded new image must be placed via a "new:X" token in ImageOrder. An uploaded
        // image that no token references would orphan in S3 and never appear on the product, so
        // require ImageOrder to reference exactly the indices [0, NewImages.Count).
        RuleFor(x => x)
            .Must(cmd =>
            {
                if (cmd.NewImages is not { Count: > 0 })
                    return true;

                var referencedNewIndices = (cmd.ImageOrder ?? [])
                    .Select(ImageOrderParser.Parse)
                    .Where(r => r.IsSuccess && !r.Value.IsExisting)
                    .Select(r => r.Value.Id)
                    .ToHashSet();

                return Enumerable.Range(0, cmd.NewImages.Count).All(referencedNewIndices.Contains)
                    && referencedNewIndices.All(i => i >= 0 && i < cmd.NewImages.Count);
            })
            .When(cmd => !cmd.DeleteAllImages) // the DeleteAllImages + NewImages case is caught by the rule above
            .WithMessage(localizer["Validation.Product.Images.NewImagesUnordered"]);
    }
}
