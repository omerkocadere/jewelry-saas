using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ExchangeRates.GetCashRate;

public sealed class GetCashRateQueryValidator : AbstractValidator<GetCashRateQuery>
{
    public GetCashRateQueryValidator(ILocalizer localizer)
    {
        // A note the tenant trades against lira — the pairs a spread is set on.
        RuleFor(x => x.Currency)
            .Must(unit => ValuationRates.SpreadCurrencies.Contains(unit))
            .WithMessage(localizer["ExchangeRate.CashRate.NoteOnly"]);
    }
}
