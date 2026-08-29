namespace KuyumSmart.Application.Products.MarkAsSold;

public class MarkAsSoldCommandValidator : AbstractValidator<MarkAsSoldCommand>
{
    public MarkAsSoldCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);

        RuleFor(x => x.SalePrice)
            .GreaterThan(0)
            .WithMessage("Sale price must be greater than zero.")
            .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
            .WithMessage("Sale price may not exceed 9,999,999.99.");

        RuleFor(x => x.CurrencyCode).IsInEnum().WithMessage("A valid currency must be supplied for the sale.");
    }
}
