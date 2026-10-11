namespace KuyumSmart.Application.CurrentAccounts.GetBalances;

public sealed class GetCurrentAccountBalancesQueryValidator : AbstractValidator<GetCurrentAccountBalancesQuery>
{
    public GetCurrentAccountBalancesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
    }
}
