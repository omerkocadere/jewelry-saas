namespace KuyumSmart.Application.StockPurchases.CancelStockPurchase;

public class CancelStockPurchaseCommandValidator : AbstractValidator<CancelStockPurchaseCommand>
{
    public CancelStockPurchaseCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);

        // The reason becomes the description of every reversing line, and that column is 500 wide.
        RuleFor(x => x.Reason).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
