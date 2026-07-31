namespace KuyumSmart.Application.AiStudio.Studio.Directions.RemoveThumbnail;

public sealed class RemoveCreativeDirectionThumbnailCommandValidator
    : AbstractValidator<RemoveCreativeDirectionThumbnailCommand>
{
    public RemoveCreativeDirectionThumbnailCommandValidator()
    {
        RuleFor(x => x.Key).NotEmpty().MaximumLength(64);
    }
}
