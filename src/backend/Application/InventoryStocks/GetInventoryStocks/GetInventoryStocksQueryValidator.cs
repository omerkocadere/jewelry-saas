namespace KuyumSmart.Application.InventoryStocks.GetInventoryStocks;

public class GetInventoryStocksQueryValidator : AbstractValidator<GetInventoryStocksQuery>
{
    public GetInventoryStocksQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);

        RuleFor(x => x.StoreId)
            .GreaterThan(0)
            .When(x => x.StoreId.HasValue)
            .WithMessage(localizer["Validation.StoreId.Invalid"])
            .WithName(localizer["PropertyName.StoreId"]);
    }
}
