namespace KuyumSmart.Application.Products.RestoreProduct;

public class RestoreProductCommandValidator : AbstractValidator<RestoreProductCommand>
{
    public RestoreProductCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}
