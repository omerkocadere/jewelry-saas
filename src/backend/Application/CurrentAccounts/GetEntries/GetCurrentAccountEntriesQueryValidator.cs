namespace KuyumSmart.Application.CurrentAccounts.GetEntries;

public sealed class GetCurrentAccountEntriesQueryValidator : AbstractValidator<GetCurrentAccountEntriesQuery>
{
    public GetCurrentAccountEntriesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);
    }
}
