using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ExchangeRates.GetCashRate;

public sealed class GetCashRateQueryValidator : AbstractValidator<GetCashRateQuery>
{
    public GetCashRateQueryValidator(ILocalizer localizer)
    {
        // A note the shop trades against lira — the pairs a spread is set on.
        RuleFor(x => x.Currency)
            .Must(unit => unit is SettlementUnit.USD or SettlementUnit.EUR)
            .WithMessage(localizer["ExchangeRate.CashRate.NoteOnly"]);
    }
}
