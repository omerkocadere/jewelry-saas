namespace KuyumSmart.Application.Products.GenerateProductLabelsZpl;

public sealed class GenerateProductLabelsZplCommandValidator : AbstractValidator<GenerateProductLabelsZplCommand>
{
    private const int MaxProductsPerRequest = 500;
    private const int MaxPrintCount = 50;

    public GenerateProductLabelsZplCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.ProductIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Length <= MaxProductsPerRequest)
            .WithMessage(localizer.Format("Label.Zpl.ProductIds.MaxCount", MaxProductsPerRequest))
            .Must(ids => ids.ToHashSet().Count == ids.Length)
            .WithMessage(localizer["Validation.ProductIds.Duplicate"])
            .WithName(localizer["PropertyName.ProductIds"]);

        RuleForEach(x => x.ProductIds).GreaterThan(0).WithName(localizer["PropertyName.ProductId"]);

        RuleFor(x => x.PrintCount).InclusiveBetween(1, MaxPrintCount).WithName(localizer["PropertyName.PrintCount"]);
    }
}
