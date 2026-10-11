namespace KuyumSmart.Application.VaultTransfers.GetList;

public sealed class GetVaultTransfersQueryValidator : AbstractValidator<GetVaultTransfersQuery>
{
    public GetVaultTransfersQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);
    }
}
