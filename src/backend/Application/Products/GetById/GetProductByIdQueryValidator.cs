namespace KuyumSmart.Application.Products.GetById;

public class GetProductByIdQueryValidator : AbstractValidator<GetProductByIdQuery>
{
    public GetProductByIdQueryValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Ürün ID 0'dan büyük olmalıdır.");
    }
}
