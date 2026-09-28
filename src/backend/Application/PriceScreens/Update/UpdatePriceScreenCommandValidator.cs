using KuyumSmart.Application.Valuables.Common;

namespace KuyumSmart.Application.PriceScreens.Update;

public class UpdatePriceScreenCommandValidator : AbstractValidator<UpdatePriceScreenCommand>
{
    /// <summary>More than a board can show legibly from across a shop; the catalog itself is about thirty.</summary>
    private const int MaxAssets = 60;

    public UpdatePriceScreenCommandValidator(ILocalizer localizer, PriceBoardCatalog catalog)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithName(localizer["PropertyName.Name"]);
        RuleFor(x => x.StoreId).GreaterThan(0).WithName(localizer["PropertyName.StoreId"]);
        RuleFor(x => x.Theme).IsInEnum().WithName(localizer["PropertyName.Theme"]);
        RuleFor(x => x.Announcement).MaximumLength(280).WithName(localizer["PropertyName.Announcement"]);

        RuleFor(x => x.VisibleAssets)
            .NotNull()
            .Must(assets => assets.Count <= MaxAssets)
            .WithName(localizer["PropertyName.VisibleAssets"]);

        // Only what a board can quote: a key the catalog does not know would sit on the screen as a gap
        // forever, looking like a feed that never answers.
        RuleForEach(x => x.VisibleAssets)
            .MustAsync(async (key, ct) => (await catalog.AllAsync(ct)).Any(entry => entry.Asset.AssetKey == key))
            .WithMessage((_, key) => localizer.Format("PriceScreen.Update.UnknownAsset", key));
    }
}
