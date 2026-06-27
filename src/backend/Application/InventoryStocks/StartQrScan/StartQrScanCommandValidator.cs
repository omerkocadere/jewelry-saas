namespace KuyumSmart.Application.InventoryStocks.StartQrScan;

public class StartQrScanCommandValidator : AbstractValidator<StartQrScanCommand>
{
    public StartQrScanCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.StoreId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.StoreId.Invalid"])
            .WithName(localizer["PropertyName.StoreId"]);

        // Optional category scope: null = whole store. When provided it must be a valid id;
        // existence is verified in the handler (StartCategoryNotFound).
        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .When(x => x.CategoryId.HasValue)
            .WithMessage(localizer["Validation.CategoryId.Invalid"])
            .WithName(localizer["PropertyName.CategoryId"]);

        RuleFor(x => x.Notes)
            .MaximumLength(500)
            .WithMessage(localizer.Format("Validation.Notes.MaxLength", 500))
            .WithName(localizer["PropertyName.Notes"]);
    }
}
