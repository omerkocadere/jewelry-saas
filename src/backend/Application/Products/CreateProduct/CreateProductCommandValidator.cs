using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.CreateProduct;

public sealed class CreateProductCommandValidator : ProductCommandValidatorBase<CreateProductCommand>
{
    public CreateProductCommandValidator(IOptions<ImageOptions> imageOptions, ILocalizer localizer)
        : base(imageOptions.Value, localizer)
    {
        var options = imageOptions.Value;

        // Code is optional — auto-generated as {CategoryCode}{sequence:D5} when blank.
        // [FromForm] sends "" for empty text fields, so we guard with IsNullOrWhiteSpace.
        When(x => !string.IsNullOrWhiteSpace(x.Code), () => RuleFor(x => x.Code).ProductCode(localizer));

        // A piece is sold on a fiş, never by typing the state — see ProductErrors.SaleStateNotEditable.
        RuleFor(x => x.State)
            .NotEqual(ProductState.Sold)
            .WithMessage(localizer[ProductErrors.SaleStateNotEditable.Code])
            .WithName(localizer["PropertyName.State"]);

        // Unbarcoded goods are gold by hallmark and by gram, so only a piece that has both can be
        // labelled out of them — and an alloyed hallmark at that: 24 ayar is gram altın, never jewellery,
        // so a drawer holds no unbarcoded goods at it. Which drawer, and whether it holds enough, is the
        // handler's to say.
        RuleFor(x => x.SourceVaultId)
            .GreaterThan(0)
            .Must(
                (command, _) =>
                    command is { PricingMode: PricingMode.GramBased, MetalType: MetalType.Gold, Purity: { } purity }
                    && KaratFineness.AlloyedGoldKarats.Contains(purity)
            )
            .When(x => x.SourceVaultId.HasValue)
            .WithMessage(localizer[ProductErrors.UnbarcodedSourceNeedsGoldWeight.Code])
            .WithName(localizer["PropertyName.VaultId"]);

        var imageValidator = new ProductImageFileValidator(options, localizer);

        RuleFor(x => x.Images)
            .Must(images => images == null || images.Count <= options.MaxImageCount)
            .WithMessage(localizer.Format("Validation.Product.Images.MaxCount", options.MaxImageCount))
            .WithName(localizer["PropertyName.Images"]);

        RuleForEach(x => x.Images).SetValidator(imageValidator);
    }
}
