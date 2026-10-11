namespace KuyumSmart.Application.Counterparties.Crm.SetSpecialDates;

public class SetSpecialDatesCommandValidator : AbstractValidator<SetSpecialDatesCommand>
{
    /// <summary>Own birthday, spouse, a couple of children, an anniversary — past this it is a list.</summary>
    private const int MaxDates = 20;

    /// <summary>
    /// The earliest date the calendar accepts. Anything before it is a typo, and a typo here is a
    /// reminder that never fires.
    /// </summary>
    private static readonly DateOnly EarliestDate = new(1900, 1, 1);

    public SetSpecialDatesCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CounterpartyId).GreaterThan(0).WithName(localizer["PropertyName.CounterpartyId"]);
        RuleFor(x => x.Dates)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(d => d.Count <= MaxDates)
            .WithName(localizer["PropertyName.Date"]);

        RuleForEach(x => x.Dates)
            .ChildRules(date =>
            {
                date.RuleFor(d => d.Kind).IsInEnum().WithName(localizer["PropertyName.Type"]);
                date.RuleFor(d => d.Date).GreaterThanOrEqualTo(EarliestDate).WithName(localizer["PropertyName.Date"]);
                date.RuleFor(d => d.Label).MaximumLength(100).WithName(localizer["PropertyName.Label"]);
            });
    }
}
