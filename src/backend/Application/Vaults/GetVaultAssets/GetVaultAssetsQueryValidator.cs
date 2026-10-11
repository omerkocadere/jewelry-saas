using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.GetVaultAssets;

public sealed class GetVaultAssetsQueryValidator : AbstractValidator<GetVaultAssetsQuery>
{
    public GetVaultAssetsQueryValidator(ILocalizer localizer) => this.ApplyVaultScopeRules(localizer);
}
