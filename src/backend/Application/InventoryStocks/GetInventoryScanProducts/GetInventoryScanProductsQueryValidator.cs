namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanProducts;

public class GetInventoryScanProductsQueryValidator : AbstractValidator<GetInventoryScanProductsQuery>
{
    public GetInventoryScanProductsQueryValidator()
    {
        RuleFor(x => x.InventoryStockId).GreaterThan(0);
        RuleFor(x => x.ProductType).IsInEnum();
    }
}
