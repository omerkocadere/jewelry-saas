using KuyumSmart.Application.Admin.ShortCodes;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Products.GetByShortCode;

public class GetProductByShortCodeQueryValidator : AbstractValidator<GetProductByShortCodeQuery>
{
    public GetProductByShortCodeQueryValidator(IOptions<ShortCodeOptions> options)
    {
        var minLength = options.Value.MinLength;

        RuleFor(x => x.ShortCode).NotEmpty().MinimumLength(minLength).MaximumLength(50);
    }
}
