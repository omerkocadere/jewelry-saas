namespace KuyumSmart.Application.AiStudio.Studio.Scenes.UploadThumbnail;

public sealed class UploadSceneFamilyThumbnailCommandValidator : AbstractValidator<UploadSceneFamilyThumbnailCommand>
{
    public UploadSceneFamilyThumbnailCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        // Image-level validation (format, size, resolution) happens in the asset service via ImageDecoder —
        // the same authoritative path every upload in the codebase goes through.
        RuleFor(x => x.Content).NotNull();
    }
}
