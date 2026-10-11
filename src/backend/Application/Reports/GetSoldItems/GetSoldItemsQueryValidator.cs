namespace KuyumSmart.Application.Reports.GetSoldItems;

public sealed class GetSoldItemsQueryValidator : AbstractValidator<GetSoldItemsQuery>
{
    public GetSoldItemsQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);
    }
}
