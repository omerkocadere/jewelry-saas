namespace KuyumSmart.Application.AiStudio.Credits.GetLedger;

public sealed class GetCreditLedgerQueryValidator : AbstractValidator<GetCreditLedgerQuery>
{
    public GetCreditLedgerQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
    }
}
