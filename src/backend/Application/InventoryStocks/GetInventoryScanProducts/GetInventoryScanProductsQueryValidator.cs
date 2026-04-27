namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanProducts;

public class GetInventoryScanProductsQueryValidator : AbstractValidator<GetInventoryScanProductsQuery>
{
    public GetInventoryScanProductsQueryValidator()
    {
        RuleFor(x => x.InventoryStockId).GreaterThan(0);
        RuleFor(x => x.ProductType).IsInEnum();
        RuleFor(x => x.StoreId!.Value).GreaterThan(0).When(x => x.StoreId.HasValue);
        RuleFor(x => x.State!.Value).IsInEnum().When(x => x.State.HasValue);
    }
}
