namespace KuyumSmart.Application.Transfers.Approve;

public class ApproveTransferRequestCommandValidator : AbstractValidator<ApproveTransferRequestCommand>
{
    public ApproveTransferRequestCommandValidator()
    {
        RuleFor(x => x.TransferRequestId).GreaterThan(0);
        RuleFor(x => x.ReviewNote).MaximumLength(500).When(x => x.ReviewNote is not null);
    }
}
