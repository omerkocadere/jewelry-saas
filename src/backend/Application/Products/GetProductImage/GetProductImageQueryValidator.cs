namespace KuyumSmart.Application.Products.GetProductImage;

public class GetProductImageQueryValidator : AbstractValidator<GetProductImageQuery>
{
    /// <summary>Matches the Product.ShortCode column width (see ProductConfiguration).</summary>
    private const int MaxShortCodeLength = 50;

    public GetProductImageQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.ShortCode)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(MaxShortCodeLength)
            .WithName(localizer["PropertyName.ShortCode"]);

        // Size is intentionally not validated here: the handler resolves it via
        // ProductImageVariantExtensions.TryParseServable and fails with the localized
        // Product.Image.SizeInvalid error, so every bad size gets one consistent response shape.
    }
}
