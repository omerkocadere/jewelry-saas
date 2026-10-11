namespace KuyumSmart.Application.Vaults.GetVaults;

public sealed class GetVaultsQueryValidator : AbstractValidator<GetVaultsQuery>
{
    public GetVaultsQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
    }
}
