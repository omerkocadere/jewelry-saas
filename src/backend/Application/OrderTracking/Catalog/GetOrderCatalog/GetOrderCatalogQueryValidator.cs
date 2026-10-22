using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Catalog.GetOrderCatalog;

public sealed class GetOrderCatalogQueryValidator : AbstractValidator<GetOrderCatalogQuery>
{
    public GetOrderCatalogQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplySearchTermRule(OrderCatalogProduct.SearchKeyMaxLength, localizer);
    }
}
