using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.CreateVault;

public class CreateVaultCommandValidator : AbstractValidator<CreateVaultCommand>
{
    public CreateVaultCommandValidator(ILocalizer localizer)
    {
        this.ApplyVaultCardRules(localizer);

        RuleFor(x => x.StoreId).GreaterThan(0).WithName(localizer["PropertyName.StoreId"]);
    }
}
