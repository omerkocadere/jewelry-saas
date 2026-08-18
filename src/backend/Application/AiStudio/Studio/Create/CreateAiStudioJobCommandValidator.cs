using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Create;

public sealed class CreateAiStudioJobCommandValidator : AbstractValidator<CreateAiStudioJobCommand>
{
    public CreateAiStudioJobCommandValidator(IOptions<AiStudioRenderOptions> renderOptions)
    {
        // The floor is configuration, not a constant: production asks for at least two frames so a miss reads
        // as one bad frame rather than a broken tool, while development renders one to exercise the path
        // cheaply (AiStudioRenderOptions). This command is the NEW-render path only — edit and upscale are
        // separate commands — so the floor lands exactly where the product rule means it to, with no branching.
        RuleFor(x => x.VariationCount)
            .InclusiveBetween(renderOptions.Value.MinVariationsPerJob, AiStudioChannels.MaxVariationsPerJob);

        // Exactly one source: the uploaded stream (upload path) or a product gallery image (product path).
        RuleFor(x => x.Source).NotNull().When(x => x.SourceProductImageId is null);
        RuleFor(x => x.SourceProductImageId).GreaterThan(0).When(x => x.SourceProductImageId.HasValue);
        // The other half of "exactly one": reject the ambiguous both-set case. Without this the handler
        // silently prefers the product image and discards the uploaded stream, breaking the contract above.
        // (SourceRecipeAssetId + Source together is legitimate — reproduce a recipe on a fresh upload — so it
        // is intentionally not covered here.)
        RuleFor(x => x.Source).Null().When(x => x.SourceProductImageId.HasValue);

        // When reproducing a look, the source asset id must be a real id.
        RuleFor(x => x.SourceRecipeAssetId).GreaterThan(0).When(x => x.SourceRecipeAssetId.HasValue);

        // Same for a gallery inspiration — the other way to reproduce a look.
        RuleFor(x => x.SourceInspirationId).GreaterThan(0).When(x => x.SourceInspirationId.HasValue);

        // At most ONE recipe source. Both set is a contradiction: the handler's direction resolution would
        // silently prefer the inspiration and drop the asset recipe. The frontend models these as a union so it
        // cannot send both — but nothing on the wire enforces that, and this is the only place that can.
        RuleFor(x => x.SourceRecipeAssetId).Null().When(x => x.SourceInspirationId.HasValue);

        // Channel-aware inputs. Channel is required and must be a known value (it drives cost + output size).
        // This is also what rejects a channel that no longer exists: AiStudioChannels.Definition throws on an
        // unresolvable value and the runner reaches it AFTER credits are charged, so catching it here is the
        // difference between a 400 and a failed-then-refunded job.
        RuleFor(x => x.Channel).IsInEnum();

        // The scene is a REQUIRED choice on the plain path. It used to be optional: an untouched picker fell
        // through to the hidden "auto" row, whose sentence is the weakest in the catalog — it names no surface,
        // no light and no palette, where every real scene names all three. So the jeweler who chose nothing got
        // the dullest render the system can produce, and no screen ever told them a choice had been made for
        // them. Requiring it costs one click on the flow's main path and removes the only way to land there.
        //
        // The two reproduce paths stay exempt by design: both derive the scene from what they reproduce (a
        // library asset's recipe, or a curated inspiration), so a tile would be ignored even if it were sent —
        // the handler already documents that `creativeDirectionKey` loses to a recipe source.
        //
        // Only emptiness is checked here. Whether the key NAMES a live scene stays in the handler, because the
        // catalog is DB-driven: a validator cannot know the valid set without a query, and the handler already
        // does exactly that lookup (including the `key != "auto"` exemption for the fallback row).
        RuleFor(x => x.CreativeDirectionKey)
            .NotEmpty()
            .When(x => x.SourceRecipeAssetId is null && x.SourceInspirationId is null);

        // Matches the UserDirection column limit (AiStudioJobConfiguration). Null/blank is allowed (passes).
        RuleFor(x => x.UserDirection).MaximumLength(500);
    }
}
