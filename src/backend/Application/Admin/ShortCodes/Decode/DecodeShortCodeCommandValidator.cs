namespace KuyumSmart.Application.Admin.ShortCodes.Decode;

using KuyumSmart.Application.Admin.ShortCodes;
using Microsoft.Extensions.Options;

public class DecodeShortCodeCommandValidator : AbstractValidator<DecodeShortCodeCommand>
{
    public DecodeShortCodeCommandValidator(IOptions<ShortCodeOptions> options)
    {
        var minLength = options?.Value?.MinLength ?? 6;

        RuleFor(x => x.ShortCode)
            .NotEmpty()
            .WithMessage("ShortCode boş olamaz.")
            .MinimumLength(minLength)
            .WithMessage($"ShortCode en az {minLength} karakter olmalıdır.");
    }
}
