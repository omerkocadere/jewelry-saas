namespace KuyumSmart.Application.AiStudio.Studio.Library;

public sealed class GetAiStudioLibraryQueryValidator : AbstractValidator<GetAiStudioLibraryQuery>
{
    public GetAiStudioLibraryQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);

        // Shape only. Whether the caller MAY see this tenant is not checked here and must not be: the global
        // tenant filter already makes a foreign id return nothing (see the query's doc), and a validator that
        // rejected it would leak which tenant ids exist.
        RuleFor(x => x.TenantId).GreaterThan(0).When(x => x.TenantId.HasValue);

        RuleForEach(x => x.CreatedByUserIds).GreaterThan(0);
    }
}
