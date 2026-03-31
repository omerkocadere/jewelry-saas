namespace KuyumSmart.Application.Products.BulkPermanentDelete;

public class BulkPermanentDeleteProductsCommandValidator : AbstractValidator<BulkPermanentDeleteProductsCommand>
{
    private const int MaxProductIds = 100;

    public BulkPermanentDeleteProductsCommandValidator()
    {
        RuleFor(x => x.ProductIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Count <= MaxProductIds)
            .WithMessage($"Cannot delete more than {MaxProductIds} products at once.")
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage("Duplicate product IDs are not allowed.");

        RuleForEach(x => x.ProductIds).GreaterThan(0);
    }
}
