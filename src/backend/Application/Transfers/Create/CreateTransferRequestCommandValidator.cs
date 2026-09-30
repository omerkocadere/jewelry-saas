namespace KuyumSmart.Application.Transfers.Create;

public class CreateTransferRequestCommandValidator : AbstractValidator<CreateTransferRequestCommand>
{
    public CreateTransferRequestCommandValidator()
    {
        RuleFor(x => x.TargetStoreId).GreaterThan(0);
        RuleFor(x => x.ProductIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage("Duplicate product IDs are not allowed.")
            .Must(ids => ids.Count <= 100)
            .WithMessage("Maximum 100 products per transfer request.");
        RuleForEach(x => x.ProductIds).GreaterThan(0);
        RuleFor(x => x.Description).MaximumLength(500).When(x => x.Description is not null);
    }
}
