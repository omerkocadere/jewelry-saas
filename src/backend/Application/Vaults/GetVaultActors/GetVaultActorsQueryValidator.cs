using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.GetVaultActors;

public sealed class GetVaultActorsQueryValidator : AbstractValidator<GetVaultActorsQuery>
{
    public GetVaultActorsQueryValidator(ILocalizer localizer) => this.ApplyVaultScopeRules(localizer);
}
