namespace KuyumSmart.Application.Admin.ShortCodes.Decode;

using KuyumSmart.Application.Admin.ShortCodes;
using Microsoft.Extensions.Options;

public class DecodeShortCodeCommandValidator : AbstractValidator<DecodeShortCodeCommand>
{
    public DecodeShortCodeCommandValidator(IOptions<ShortCodeOptions> options, IValidationLocalizer localizer)
    {
        var minLength = options?.Value?.MinLength ?? 6;

        RuleFor(x => x.ShortCode)
            .NotEmpty()
            .MinimumLength(minLength)
            .WithName(_ => localizer["PropertyName.ShortCode"]);
    }
}
