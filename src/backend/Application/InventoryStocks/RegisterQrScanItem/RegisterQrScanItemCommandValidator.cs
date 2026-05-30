namespace KuyumSmart.Application.InventoryStocks.RegisterQrScanItem;

public class RegisterQrScanItemCommandValidator : AbstractValidator<RegisterQrScanItemCommand>
{
    public RegisterQrScanItemCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.InventoryStockId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.InventoryStockId.Invalid"])
            .WithName(localizer["PropertyName.InventoryStockId"]);

        RuleFor(x => x.Code)
            .NotEmpty()
            .WithMessage(localizer["Validation.Code.Required"])
            .MaximumLength(50)
            .WithMessage(localizer["Validation.Code.MaxLength"])
            .WithName(localizer["PropertyName.Code"]);

        RuleFor(x => x.CodeType).IsInEnum().WithName("CodeType");
    }
}
