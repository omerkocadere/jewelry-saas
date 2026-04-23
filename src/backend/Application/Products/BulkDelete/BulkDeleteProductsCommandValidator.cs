namespace KuyumSmart.Application.Products.BulkDelete;

public class BulkDeleteProductsCommandValidator : AbstractValidator<BulkDeleteProductsCommand>
{
    private const int MaxProductIds = 100;

    public BulkDeleteProductsCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.ProductIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Count <= MaxProductIds)
            .WithMessage(localizer.Format("Validation.BulkDelete.TooManyIds", MaxProductIds))
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage(localizer["Validation.ProductIds.Duplicate"]);

        RuleForEach(x => x.ProductIds).GreaterThan(0);
    }
}
