namespace KuyumSmart.Application.Vaults.CancelEntry;

public class CancelVaultEntryCommandValidator : AbstractValidator<CancelVaultEntryCommand>
{
    public CancelVaultEntryCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);

        RuleFor(x => x.TransactionId).GreaterThan(0).WithName(localizer["PropertyName.TransactionId"]);

        // Written onto the reversal lines as their description, so it has the same room a hand-typed
        // entry's note has.
        RuleFor(x => x.Reason).MaximumLength(500).WithName(localizer["PropertyName.Reason"]);
    }
}
