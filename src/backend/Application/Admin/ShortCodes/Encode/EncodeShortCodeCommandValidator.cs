namespace KuyumSmart.Application.Admin.ShortCodes.Encode;

public class EncodeShortCodeCommandValidator : AbstractValidator<EncodeShortCodeCommand>
{
    public EncodeShortCodeCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.TenantId.Invalid"])
            .WithName(_ => localizer["PropertyName.TenantId"]);

        RuleFor(x => x.ProductId)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.Product.Id.Invalid"])
            .WithName(_ => localizer["PropertyName.ProductId"]);
    }
}
