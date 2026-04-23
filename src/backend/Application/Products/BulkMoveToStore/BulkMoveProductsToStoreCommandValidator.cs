namespace KuyumSmart.Application.Products.BulkMoveToStore;

public class BulkMoveProductsToStoreCommandValidator : AbstractValidator<BulkMoveProductsToStoreCommand>
{
    private const int MaxProductIds = 100;

    public BulkMoveProductsToStoreCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.ProductIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Count <= MaxProductIds)
            .WithMessage(localizer.Format("Validation.BulkMove.TooManyIds", MaxProductIds))
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage(localizer["Validation.ProductIds.Duplicate"]);

        RuleForEach(x => x.ProductIds).GreaterThan(0);

        RuleFor(x => x.TargetStoreId).GreaterThan(0);
    }
}
