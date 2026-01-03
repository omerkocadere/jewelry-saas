namespace KuyumSmart.Application.Admin.ShortCodes.Encode;

public class EncodeShortCodeCommandValidator : AbstractValidator<EncodeShortCodeCommand>
{
    public EncodeShortCodeCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0).WithMessage("TenantId sıfırdan büyük olmalıdır.");

        RuleFor(x => x.ProductId).GreaterThan(0).WithMessage("ProductId sıfırdan büyük olmalıdır.");
    }
}
