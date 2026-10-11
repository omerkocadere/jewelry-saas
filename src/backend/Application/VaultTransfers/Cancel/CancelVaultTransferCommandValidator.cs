namespace KuyumSmart.Application.VaultTransfers.Cancel;

public class CancelVaultTransferCommandValidator : AbstractValidator<CancelVaultTransferCommand>
{
    public CancelVaultTransferCommandValidator(ILocalizer localizer)
    {
        // The note lands in the same ReviewNote column a review writes (nvarchar(500)); past it the save
        // throws a truncation error, a 500 where the caller is owed a 400.
        RuleFor(x => x.Note).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
