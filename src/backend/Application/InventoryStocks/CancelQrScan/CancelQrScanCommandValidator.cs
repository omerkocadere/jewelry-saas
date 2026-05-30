namespace KuyumSmart.Application.InventoryStocks.CancelQrScan;

public class CancelQrScanCommandValidator : AbstractValidator<CancelQrScanCommand>
{
    public CancelQrScanCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.InventoryStockId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.InventoryStockId.Invalid"])
            .WithName(localizer["PropertyName.InventoryStockId"]);
    }
}
