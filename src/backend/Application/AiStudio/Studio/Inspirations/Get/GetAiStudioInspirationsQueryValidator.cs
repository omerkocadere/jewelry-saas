namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Get;

public sealed class GetAiStudioInspirationsQueryValidator : AbstractValidator<GetAiStudioInspirationsQuery>
{
    public GetAiStudioInspirationsQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
    }
}
