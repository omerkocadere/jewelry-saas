namespace KuyumSmart.Application.StockPurchases.GetStockPurchases;

public sealed class GetStockPurchasesQueryValidator : AbstractValidator<GetStockPurchasesQuery>
{
    public GetStockPurchasesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);
    }
}
