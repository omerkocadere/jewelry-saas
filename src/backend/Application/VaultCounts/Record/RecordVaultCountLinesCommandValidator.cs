namespace KuyumSmart.Application.VaultCounts.Record;

public class RecordVaultCountLinesCommandValidator : AbstractValidator<RecordVaultCountLinesCommand>
{
    public RecordVaultCountLinesCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CountId).GreaterThan(0);
        RuleFor(x => x.Entries).NotEmpty().WithName(localizer["PropertyName.Items"]);

        RuleForEach(x => x.Entries)
            .ChildRules(entry =>
            {
                entry.RuleFor(e => e.LineId).GreaterThan(0);

                // Null is allowed — it clears the line back to uncounted. Zero is allowed too, and is a
                // different fact: the seller looked and there was nothing there. Only a negative figure
                // is refused, because a drawer cannot hold less than nothing.
                entry
                    .RuleFor(e => e.CountedQuantity)
                    .GreaterThanOrEqualTo(0)
                    .When(e => e.CountedQuantity is not null)
                    .WithName(localizer["PropertyName.Quantity"]);
            });
    }
}
