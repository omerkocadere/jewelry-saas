namespace KuyumSmart.Application.VaultTransfers.Review;

public class ReviewVaultTransferCommandValidator : AbstractValidator<ReviewVaultTransferCommand>
{
    public ReviewVaultTransferCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TransferId).GreaterThan(0);
        RuleFor(x => x.Decision).IsInEnum();
        RuleFor(x => x.ReviewNote).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
