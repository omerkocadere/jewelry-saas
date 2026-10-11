namespace KuyumSmart.Application.Transfers.GetList;

public sealed class GetTransferRequestsQueryValidator : AbstractValidator<GetTransferRequestsQuery>
{
    public GetTransferRequestsQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplyDateRangeRules(x => x.CreatedAfter, x => x.CreatedBefore, localizer);
    }
}
