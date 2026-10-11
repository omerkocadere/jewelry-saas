namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanProducts;

public class GetInventoryScanProductsQueryValidator : AbstractValidator<GetInventoryScanProductsQuery>
{
    public GetInventoryScanProductsQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);

        RuleFor(x => x.InventoryStockId).GreaterThan(0);

        RuleFor(x => x.ProductType).IsInEnum().WithMessage(localizer["Validation.Enum.Invalid"]);

        RuleFor(x => x.StoreId!.Value).GreaterThan(0).When(x => x.StoreId.HasValue);

        RuleFor(x => x.State!.Value)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .When(x => x.State.HasValue)
            .WithName(localizer["PropertyName.State"]);
    }
}
