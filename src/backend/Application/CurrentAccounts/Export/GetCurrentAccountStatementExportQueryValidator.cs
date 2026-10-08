namespace KuyumSmart.Application.CurrentAccounts.Export;

/// <summary>
/// The same rules as the on-screen statement. They are restated rather than shared because the two
/// requests are separate contracts — a range the screen refuses must not become exportable by
/// reaching for the file instead.
/// </summary>
public class GetCurrentAccountStatementExportQueryValidator : AbstractValidator<GetCurrentAccountStatementExportQuery>
{
    public GetCurrentAccountStatementExportQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CounterpartyId).GreaterThan(0).WithName(localizer["PropertyName.CounterpartyId"]);
        RuleFor(x => x.Unit).IsInEnum().WithName(localizer["PropertyName.Unit"]);
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithName(localizer["PropertyName.Date"]);
    }
}
