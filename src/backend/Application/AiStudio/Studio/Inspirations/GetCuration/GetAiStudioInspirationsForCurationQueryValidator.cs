namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.GetCuration;

public sealed class GetAiStudioInspirationsForCurationQueryValidator
    : AbstractValidator<GetAiStudioInspirationsForCurationQuery>
{
    public GetAiStudioInspirationsForCurationQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
    }
}
