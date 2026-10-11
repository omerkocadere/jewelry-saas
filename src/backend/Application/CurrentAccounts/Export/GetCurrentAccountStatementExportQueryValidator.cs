namespace KuyumSmart.Application.CurrentAccounts.Export;

public class GetCurrentAccountStatementExportQueryValidator : AbstractValidator<GetCurrentAccountStatementExportQuery>
{
    public GetCurrentAccountStatementExportQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CounterpartyId).GreaterThan(0).WithName(localizer["PropertyName.CounterpartyId"]);
        RuleFor(x => x.Unit).IsInEnum().WithName(localizer["PropertyName.Unit"]);

        // A backwards range is not an empty statement, it is a mistake — and it would print an
        // opening balance that includes movements the page then claims are outside it. Asked only of
        // a period with both ends: an open one cannot be backwards.
        RuleFor(x => x.To)
            .GreaterThanOrEqualTo(x => x.From)
            .When(x => x.From.HasValue && x.To.HasValue)
            .WithName(localizer["PropertyName.Date"]);
    }
}
