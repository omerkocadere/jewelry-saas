using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.UpdateVault;

public class UpdateVaultCommandValidator : AbstractValidator<UpdateVaultCommand>
{
    public UpdateVaultCommandValidator(ILocalizer localizer)
    {
        this.ApplyVaultCardRules(localizer);

        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);
        RuleFor(x => x.StoreId).GreaterThan(0).WithName(localizer["PropertyName.StoreId"]);
    }
}
