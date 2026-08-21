namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Promote;

public sealed class PromoteAssetToInspirationCommandValidator : AbstractValidator<PromoteAssetToInspirationCommand>
{
    public PromoteAssetToInspirationCommandValidator()
    {
        // The command's only field. Title, note and the curator's free-text direction used to be validated here;
        // promotion is one click now, so none of them arrive — the caption and note are edited afterwards on the
        // curation screen (and validated there), and the direction is stripped rather than supplied.
        RuleFor(x => x.SourceAssetId).GreaterThan(0);
    }
}
