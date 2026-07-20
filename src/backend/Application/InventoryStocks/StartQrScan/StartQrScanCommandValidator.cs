using KuyumSmart.Domain.Products;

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

        // Optional karat scope: null = all karats. Gold only for now (silver out of scope).
        RuleFor(x => x.Purity)
            .Must(p => KaratFineness.GoldKarats.Contains(p!.Value))
            .When(x => x.Purity.HasValue)
            .WithMessage(localizer["Validation.Purity.NotGold"])
            .WithName(localizer["PropertyName.Purity"]);

        RuleFor(x => x.Notes)
            .MaximumLength(500)
            .WithMessage(localizer.Format("Validation.Notes.MaxLength", 500))
            .WithName(localizer["PropertyName.Notes"]);
    }
}
