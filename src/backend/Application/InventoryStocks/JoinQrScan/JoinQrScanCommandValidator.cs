namespace KuyumSmart.Application.InventoryStocks.JoinQrScan;

public class JoinQrScanCommandValidator : AbstractValidator<JoinQrScanCommand>
{
    public JoinQrScanCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.InventoryStockId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.InventoryStockId.Invalid"])
            .WithName(localizer["PropertyName.InventoryStockId"]);
    }
}
