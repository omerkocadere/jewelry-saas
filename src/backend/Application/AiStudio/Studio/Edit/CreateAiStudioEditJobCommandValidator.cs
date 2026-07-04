namespace KuyumSmart.Application.AiStudio.Studio.Edit;

public sealed class CreateAiStudioEditJobCommandValidator : AbstractValidator<CreateAiStudioEditJobCommand>
{
    public CreateAiStudioEditJobCommandValidator()
    {
        RuleFor(x => x.SourceAssetId).GreaterThan(0);

        // Exactly ONE non-blank instruction, capped at the EditInstruction column limit
        // (AiStudioJobConfiguration). No content filtering — the identity lock + end guard in every prompt
        // are the real, language-agnostic guarantee (same policy as UserDirection).
        RuleFor(x => x.Instruction).NotEmpty().MaximumLength(500);
    }
}
