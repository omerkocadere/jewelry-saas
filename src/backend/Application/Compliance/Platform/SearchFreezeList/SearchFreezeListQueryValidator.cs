namespace KuyumSmart.Application.Compliance.Platform.SearchFreezeList;

public class SearchFreezeListQueryValidator : AbstractValidator<SearchFreezeListQuery>
{
    public SearchFreezeListQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Term)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(100)
            .WithName(localizer["PropertyName.SearchTerm"]);
    }
}
