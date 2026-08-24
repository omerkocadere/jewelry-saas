using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ExchangeRates.GetMetalGramRate;

public sealed class GetMetalGramRateQueryValidator : AbstractValidator<GetMetalGramRateQuery>
{
    public GetMetalGramRateQueryValidator()
    {
        RuleFor(x => x.Currency).IsInEnum();

        // A money unit has no gram rate at all, and the service treats one as a programmer error.
        // Caught here so a malformed request is a 400 naming the field rather than a 500.
        RuleFor(x => x.Unit).IsInEnum().Must(u => u.IsMetal()).WithMessage("ExchangeRate.GramRate.UnitNotMetal");
    }
}
