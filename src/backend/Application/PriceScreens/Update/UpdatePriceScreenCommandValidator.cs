using KuyumSmart.Application.PriceScreens.Common;

namespace KuyumSmart.Application.PriceScreens.Update;

public class UpdatePriceScreenCommandValidator : AbstractValidator<UpdatePriceScreenCommand>
{
    /// <summary>More than a board can show legibly from across a tenant; the catalog itself is about thirty.</summary>
    private const int MaxAssets = 60;

    public UpdatePriceScreenCommandValidator(ILocalizer localizer, PriceScreenCatalog catalog)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithName(localizer["PropertyName.Name"]);
        RuleFor(x => x.StoreId).GreaterThan(0).WithName(localizer["PropertyName.StoreId"]);
        RuleFor(x => x.Theme).IsInEnum().WithName(localizer["PropertyName.Theme"]);
        RuleFor(x => x.Announcement).MaximumLength(280).WithName(localizer["PropertyName.Announcement"]);

        // Stop at NotNull: FluentValidation runs the whole chain by default, and Must would then count a
        // null list — a 500 where the caller is owed a 400.
        RuleFor(x => x.VisibleAssets)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(assets => assets.Count <= MaxAssets)
            .WithName(localizer["PropertyName.VisibleAssets"]);

        // Only what a board can quote: a key the catalog does not know would sit on the screen as a gap
        // forever, looking like a feed that never answers. The catalog is built once for the whole list, not
        // once per key, and each unknown key is still reported at its own index.
        RuleFor(x => x.VisibleAssets)
            .CustomAsync(
                async (keys, context, ct) =>
                {
                    var known = (await catalog.AllAsync(ct))
                        .Select(line => line.AssetKey)
                        .ToHashSet(StringComparer.Ordinal);

                    for (var i = 0; i < keys.Count; i++)
                    {
                        if (!known.Contains(keys[i]))
                            context.AddFailure(
                                $"{nameof(UpdatePriceScreenCommand.VisibleAssets)}[{i}]",
                                localizer.Format("PriceScreen.Update.UnknownAsset", keys[i])
                            );
                    }
                }
            )
            .When(x => x.VisibleAssets is not null);
    }
}
