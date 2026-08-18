using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Create;

/// <summary>
/// What is left to check once the command's shape carries the rest. The rules that forbade "both sources set",
/// "neither source set" and "two recipe sources at once" are gone: <see cref="AiStudioJobSource"/> and
/// <see cref="AiStudioJobRecipe"/> are closed types, so those requests cannot be built. The recipe's own
/// well-formedness is decided once, in <see cref="AiStudioJobRecipe.From"/>, where the flat wire fields are
/// turned into the choice.
/// </summary>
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

        // Channel drives cost and output size, so it must be a known value. This is also what rejects a channel
        // that no longer exists: AiStudioChannels.Definition throws on an unresolvable one and the runner
        // reaches it AFTER credits are charged, so catching it here is the difference between a 400 and a
        // failed-then-refunded job.
        RuleFor(x => x.Channel).IsInEnum();

        // Matches the UserDirection column limit (AiStudioJobConfiguration). Null/blank is allowed (passes).
        RuleFor(x => x.UserDirection).MaximumLength(500);
    }
}
