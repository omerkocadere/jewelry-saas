using KuyumSmart.Application.Counterparties.Common;

namespace KuyumSmart.Application.Counterparties.UpdateCounterparty;

public class UpdateCounterpartyCommandValidator : AbstractValidator<UpdateCounterpartyCommand>
{
    public UpdateCounterpartyCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);

        this.ApplyCounterpartyCardRules(localizer);
    }
}
