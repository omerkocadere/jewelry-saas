namespace KuyumSmart.Application.AiStudio.Studio.Upscale;

public sealed class CreateAiStudioUpscaleJobCommandValidator : AbstractValidator<CreateAiStudioUpscaleJobCommand>
{
    public CreateAiStudioUpscaleJobCommandValidator()
    {
        RuleFor(x => x.SourceAssetId).GreaterThan(0);
    }
}
