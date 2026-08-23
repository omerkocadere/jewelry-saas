namespace KuyumSmart.Application.VaultCounts.Start;

public class StartVaultCountCommandValidator : AbstractValidator<StartVaultCountCommand>
{
    public StartVaultCountCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);
        RuleFor(x => x.Notes).MaximumLength(1000).WithName(localizer["PropertyName.Notes"]);
    }
}
