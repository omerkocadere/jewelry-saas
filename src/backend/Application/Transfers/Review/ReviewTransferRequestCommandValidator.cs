namespace KuyumSmart.Application.Transfers.Review;

public class ReviewTransferRequestCommandValidator : AbstractValidator<ReviewTransferRequestCommand>
{
    public ReviewTransferRequestCommandValidator()
    {
        RuleFor(x => x.TransferRequestId).GreaterThan(0);
        RuleFor(x => x.ReviewNote).MaximumLength(500).When(x => x.ReviewNote is not null);
    }
}
