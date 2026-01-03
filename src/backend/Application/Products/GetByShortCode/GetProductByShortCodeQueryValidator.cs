namespace KuyumSmart.Application.Products.GetByShortCode;

public class GetProductByShortCodeQueryValidator : AbstractValidator<GetProductByShortCodeQuery>
{
    public GetProductByShortCodeQueryValidator()
    {
        // RuleFor(x => x.ShortCode)
        //     .NotEmpty()
        //     .WithMessage("Kısa kod gereklidir.")
        //     .Length(6)
        //     .WithMessage("Kısa kod tam olarak 6 karakter olmalıdır.")
        //     .Matches("^[A-Za-z0-9]+$")
        //     .WithMessage("Kısa kod sadece harf ve rakam içerebilir.");
    }
}
