namespace KuyumSmart.Application.VaultCounts.GetList;

public sealed class GetVaultCountsQueryValidator : AbstractValidator<GetVaultCountsQuery>
{
    public GetVaultCountsQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
    }
}
