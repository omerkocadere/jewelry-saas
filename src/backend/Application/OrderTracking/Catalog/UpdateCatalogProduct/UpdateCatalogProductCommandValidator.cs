using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Catalog.UpdateCatalogProduct;

public sealed class UpdateCatalogProductCommandValidator : AbstractValidator<UpdateCatalogProductCommand>
{
    public UpdateCatalogProductCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Fulfilment).IsInEnum().WithName(localizer["PropertyName.Fulfilment"]);
        RuleFor(x => x.Aliases)
            .MaximumLength(OrderCatalogProduct.AliasesMaxLength)
            .WithName(localizer["PropertyName.Aliases"]);
        RuleFor(x => x.GroupIds).NotNull().Must(ids => ids.Count <= 20).WithName(localizer["PropertyName.Groups"]);
    }
}
