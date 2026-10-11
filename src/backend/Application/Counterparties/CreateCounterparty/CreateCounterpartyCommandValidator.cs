using KuyumSmart.Application.Counterparties.Common;

namespace KuyumSmart.Application.Counterparties.CreateCounterparty;

public class CreateCounterpartyCommandValidator : AbstractValidator<CreateCounterpartyCommand>
{
    public CreateCounterpartyCommandValidator(ILocalizer localizer)
    {
        this.ApplyCounterpartyCardRules(localizer);
    }
}
