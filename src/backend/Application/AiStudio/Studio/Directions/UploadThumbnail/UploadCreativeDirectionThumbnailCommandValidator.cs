namespace KuyumSmart.Application.AiStudio.Studio.Directions.UploadThumbnail;

public sealed class UploadCreativeDirectionThumbnailCommandValidator
    : AbstractValidator<UploadCreativeDirectionThumbnailCommand>
{
    public UploadCreativeDirectionThumbnailCommandValidator()
    {
        RuleFor(x => x.Key).NotEmpty().MaximumLength(64);
        // Image-level validation (format, size, resolution) happens in the asset service via ImageDecoder —
        // the same authoritative path every upload in the codebase goes through.
        RuleFor(x => x.Content).NotNull();
    }
}
