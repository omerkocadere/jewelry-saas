namespace KuyumSmart.Application.Products.GenerateProductLabels;

public sealed class GenerateProductLabelsCommandValidator : AbstractValidator<GenerateProductLabelsCommand>
{
    private const int MaxLabelsPerRequest = 500;

    public GenerateProductLabelsCommandValidator()
    {
        RuleFor(x => x.ProductIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Length <= MaxLabelsPerRequest)
            .WithMessage($"Cannot generate more than {MaxLabelsPerRequest} labels per request.")
            .Must(ids => ids.Distinct().Count() == ids.Length)
            .WithMessage("ProductIds must not contain duplicates.");

        RuleForEach(x => x.ProductIds).GreaterThan(0).WithMessage("Each product ID must be greater than zero.");

        RuleFor(x => x.LabelType).Must(Enum.IsDefined).WithMessage("LabelType must be a valid value.");

        RuleFor(x => x.SheetSize)
            .Must(s => !s.HasValue || Enum.IsDefined(s.Value))
            .WithMessage("SheetSize must be a valid value when provided.");
    }
}
