namespace KuyumSmart.Application.Counterparties.Crm.GetCounterpartyNotes;

public sealed class GetCounterpartyNotesQueryValidator : AbstractValidator<GetCounterpartyNotesQuery>
{
    public GetCounterpartyNotesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
    }
}
