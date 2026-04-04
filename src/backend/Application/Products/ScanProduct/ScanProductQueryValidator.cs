namespace KuyumSmart.Application.Products.ScanProduct;

public class ScanProductQueryValidator : AbstractValidator<ScanProductQuery>
{
    public ScanProductQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.Code"]);
    }
}
