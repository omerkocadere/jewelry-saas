namespace KuyumSmart.Application.Products.GenerateProductLabelsPdf;

public sealed class GenerateProductLabelsPdfCommandValidator : AbstractValidator<GenerateProductLabelsPdfCommand>
{
    private const int MaxLabelsPerRequest = 500;

    public GenerateProductLabelsPdfCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.ProductIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Length <= MaxLabelsPerRequest)
            .WithMessage(localizer.Format("Label.Pdf.ProductIds.MaxCount", MaxLabelsPerRequest))
            .Must(ids => ids.ToHashSet().Count == ids.Length)
            .WithMessage(localizer["Validation.ProductIds.Duplicate"])
            .WithName(localizer["PropertyName.ProductIds"]);

        RuleForEach(x => x.ProductIds).GreaterThan(0).WithName(localizer["PropertyName.ProductId"]);

        RuleFor(x => x.LabelType)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .WithName(localizer["PropertyName.LabelType"]);

        RuleFor(x => x.SheetSize)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .WithName(localizer["PropertyName.SheetSize"]);
    }
}
