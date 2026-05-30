namespace KuyumSmart.Application.InventoryStocks.StartQrScan;

public class StartQrScanCommandValidator : AbstractValidator<StartQrScanCommand>
{
    public StartQrScanCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.StoreId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.StoreId.Invalid"])
            .WithName(localizer["PropertyName.StoreId"]);

        RuleFor(x => x.Notes)
            .MaximumLength(500)
            .WithMessage(localizer.Format("Validation.Notes.MaxLength", 500))
            .WithName(localizer["PropertyName.Notes"]);
    }
}
