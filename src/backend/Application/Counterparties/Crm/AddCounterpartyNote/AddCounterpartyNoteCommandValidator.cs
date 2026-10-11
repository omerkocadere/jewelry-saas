namespace KuyumSmart.Application.Counterparties.Crm.AddCounterpartyNote;

public class AddCounterpartyNoteCommandValidator : AbstractValidator<AddCounterpartyNoteCommand>
{
    public AddCounterpartyNoteCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CounterpartyId).GreaterThan(0).WithName(localizer["PropertyName.CounterpartyId"]);
        RuleFor(x => x.Kind).IsInEnum().WithName(localizer["PropertyName.Type"]);
        RuleFor(x => x.Body).NotEmpty().MaximumLength(2000).WithName(localizer["PropertyName.Note"]);
    }
}
