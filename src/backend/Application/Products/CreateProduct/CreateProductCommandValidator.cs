using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Products.CreateProduct;

public sealed class CreateProductCommandValidator : ProductCommandValidatorBase<CreateProductCommand>
{
    public CreateProductCommandValidator(IOptions<ImageOptions> imageOptions, ILocalizer localizer)
        : base(imageOptions.Value, localizer)
    {
        var options = imageOptions.Value;

        // Code is optional — auto-generated as {CategoryCode}-{sequence:D5} when blank.
        // [FromForm] sends "" for empty text fields, so we guard with IsNullOrWhiteSpace.
        When(
            x => !string.IsNullOrWhiteSpace(x.Code),
            () => RuleFor(x => x.Code).MaximumLength(20).WithName(localizer["PropertyName.Code"])
        );

        var imageValidator = new ProductImageFileValidator(options, localizer);

        RuleFor(x => x.Images)
            .Must(images => images == null || images.Count <= options.MaxImageCount)
            .WithMessage(localizer.Format("Validation.Product.Images.MaxCount", options.MaxImageCount))
            .WithName(localizer["PropertyName.Images"]);

        RuleForEach(x => x.Images).SetValidator(imageValidator);
    }
}
