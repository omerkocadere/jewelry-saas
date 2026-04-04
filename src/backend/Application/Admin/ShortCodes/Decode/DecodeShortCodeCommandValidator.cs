namespace KuyumSmart.Application.Admin.ShortCodes.Decode;

using KuyumSmart.Application.Admin.ShortCodes;
using Microsoft.Extensions.Options;

public class DecodeShortCodeCommandValidator : AbstractValidator<DecodeShortCodeCommand>
{
    public DecodeShortCodeCommandValidator(IOptions<ShortCodeOptions> options, ILocalizer localizer)
    {
        var minLength = options?.Value?.MinLength ?? 5;

        RuleFor(x => x.ShortCode)
            .NotEmpty()
            .MinimumLength(minLength)
            .MaximumLength(50)
            .WithName(localizer["PropertyName.ShortCode"]);
    }
}
