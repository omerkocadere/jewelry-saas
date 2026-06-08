namespace KuyumSmart.Application.Transfers.Reject;

public class RejectTransferRequestCommandValidator : AbstractValidator<RejectTransferRequestCommand>
{
    public RejectTransferRequestCommandValidator()
    {
        RuleFor(x => x.TransferRequestId).GreaterThan(0);
        RuleFor(x => x.ReviewNote).MaximumLength(500).When(x => x.ReviewNote is not null);
    }
}
