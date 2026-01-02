namespace KuyumSmart.Application.Admin.ShortCodes.Decode;

public class DecodeShortCodeCommandValidator : AbstractValidator<DecodeShortCodeCommand>
{
    public DecodeShortCodeCommandValidator()
    {
        RuleFor(x => x.ShortCode)
            .NotEmpty()
            .WithMessage("ShortCode boş olamaz.")
            .MinimumLength(6)
            .WithMessage("ShortCode en az 6 karakter olmalıdır.");
    }
}
