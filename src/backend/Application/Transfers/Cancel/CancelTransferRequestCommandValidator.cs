namespace KuyumSmart.Application.Transfers.Cancel;

public class CancelTransferRequestCommandValidator : AbstractValidator<CancelTransferRequestCommand>
{
    public CancelTransferRequestCommandValidator()
    {
        RuleFor(x => x.TransferRequestId).GreaterThan(0);
    }
}
