namespace KuyumSmart.Application.CurrentAccounts.GetStatement;

public class GetCurrentAccountStatementQueryValidator : AbstractValidator<GetCurrentAccountStatementQuery>
{
    public GetCurrentAccountStatementQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CounterpartyId).GreaterThan(0).WithName(localizer["PropertyName.CounterpartyId"]);
        RuleFor(x => x.Unit).IsInEnum().WithName(localizer["PropertyName.Unit"]);

        // A backwards range is not an empty statement, it is a mistake — and it would print an
        // opening balance that includes movements the page then claims are outside it.
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithName(localizer["PropertyName.Date"]);
    }
}
