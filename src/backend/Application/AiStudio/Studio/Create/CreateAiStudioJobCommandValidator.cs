using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Create;

public sealed class CreateAiStudioJobCommandValidator : AbstractValidator<CreateAiStudioJobCommand>
{
    public CreateAiStudioJobCommandValidator()
    {
        RuleFor(x => x.VariationCount).InclusiveBetween(1, AiStudioChannels.MaxVariationsPerJob);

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
        RuleFor(x => x.Channel).IsInEnum();
        // CreativeDirectionKey is optional (blank/null resolves to "auto" in the handler) — no rule; the
        // handler validates it against the catalog since the set of valid keys is DB-driven, not enum-driven.
        // Matches the UserDirection column limit (AiStudioJobConfiguration). Null/blank is allowed (passes).
        RuleFor(x => x.UserDirection).MaximumLength(500);
    }
}
