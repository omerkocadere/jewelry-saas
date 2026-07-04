namespace KuyumSmart.Application.AiStudio.Studio.Create;

public sealed class CreateAiStudioJobCommandValidator : AbstractValidator<CreateAiStudioJobCommand>
{
    public CreateAiStudioJobCommandValidator()
    {
        RuleFor(x => x.VariationCount).InclusiveBetween(1, 4);

        // Exactly one source: the uploaded stream (upload path) or a product gallery image (product path).
        RuleFor(x => x.Source).NotNull().When(x => x.SourceProductImageId is null);
        RuleFor(x => x.SourceProductImageId).GreaterThan(0).When(x => x.SourceProductImageId.HasValue);
        // The other half of "exactly one": reject the ambiguous both-set case. Without this the handler
        // silently prefers the product image and discards the uploaded stream, breaking the contract above.
        // (SourceRecipeAssetId + Source together is legitimate — reproduce a recipe on a fresh upload — so it
        // is intentionally not covered here.)
        RuleFor(x => x.Source).Null().When(x => x.SourceProductImageId.HasValue);

        // A normal render must pick a scene tile; recipe-reuse derives the scene from the source asset, so
        // SceneFamilyId is not required (and is ignored) in that mode.
        RuleFor(x => x.SceneFamilyId).GreaterThan(0).When(x => x.SourceRecipeAssetId is null);
        // When reproducing a look, the source asset id must be a real id.
        RuleFor(x => x.SourceRecipeAssetId).GreaterThan(0).When(x => x.SourceRecipeAssetId.HasValue);

        // Channel-aware inputs. Channel is required and must be a known value (it drives cost + output size).
        RuleFor(x => x.Channel).IsInEnum();
        // LightMode must be a known value; whether the chosen SCENE supports it is a catalog rule, checked in
        // the handler (it needs a DB read).
        RuleFor(x => x.LightMode).IsInEnum();
        RuleFor(x => x.JewelryType).IsInEnum();
        RuleFor(x => x.Mode).IsInEnum();
        // Nullable enum: IsInEnum passes when null (null = spread the channel-ranked roles across the set).
        RuleFor(x => x.PinnedRole).IsInEnum();
        // Matches the UserDirection column limit (AiStudioJobConfiguration). Null/blank is allowed (passes).
        RuleFor(x => x.UserDirection).MaximumLength(500);
    }
}
