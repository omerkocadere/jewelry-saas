namespace KuyumSmart.Application.VaultCounts.Close;

public class CloseVaultCountCommandValidator : AbstractValidator<CloseVaultCountCommand>
{
    public CloseVaultCountCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CountId).GreaterThan(0);
        RuleFor(x => x.Notes).MaximumLength(1000).WithName(localizer["PropertyName.Notes"]);
    }
}
