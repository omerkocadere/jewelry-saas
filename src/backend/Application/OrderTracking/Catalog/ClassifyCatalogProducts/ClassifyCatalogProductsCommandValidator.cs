namespace KuyumSmart.Application.OrderTracking.Catalog.ClassifyCatalogProducts;

public sealed class ClassifyCatalogProductsCommandValidator : AbstractValidator<ClassifyCatalogProductsCommand>
{
    /// <summary>A screenful of products — every web shop's catalogue, page by page.</summary>
    public const int MaxProducts = 500;

    public ClassifyCatalogProductsCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.ProductIds)
            .NotEmpty()
            .Must(ids => ids.Count <= MaxProducts)
            .WithName(localizer["PropertyName.Products"]);
        RuleFor(x => x.Fulfilment).IsInEnum().WithName(localizer["PropertyName.Fulfilment"]);

        // Something to change, or the request is a slip.
        RuleFor(x => x)
            .Must(x => x.KindId is not null || x.AddGroupIds is { Count: > 0 } || x.Fulfilment is not null)
            .WithMessage(localizer["Validation.OrderTracking.Classify.Nothing"])
            .OverridePropertyName(nameof(ClassifyCatalogProductsCommand.KindId));
    }
}
