namespace KuyumSmart.Application.Counterparties.Crm.SetMeasurements;

public class SetMeasurementsCommandValidator : AbstractValidator<SetMeasurementsCommand>
{
    /// <summary>The column is decimal(5,2) — the same as <c>Product.MeasurementValue</c>.</summary>
    private const decimal MaxValue = 999.99m;

    public SetMeasurementsCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CounterpartyId).GreaterThan(0).WithName(localizer["PropertyName.CounterpartyId"]);
        // One value per kind. Two "ring size" rows would break the unique index at SaveChanges, where
        // it becomes a 500 instead of a field error the counter can act on. One chain stopped at NotNull,
        // so a null list is refused rather than handed to Must.
        RuleFor(x => x.Measurements)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(m => m.Select(x => x.MeasurementType).Distinct().Count() == m.Count)
            .WithName(localizer["PropertyName.MeasurementValue"]);

        RuleForEach(x => x.Measurements)
            .ChildRules(measurement =>
            {
                measurement.RuleFor(m => m.MeasurementType).IsInEnum();
                measurement
                    .RuleFor(m => m.Value)
                    .GreaterThan(0)
                    .LessThanOrEqualTo(MaxValue)
                    .WithName(localizer["PropertyName.MeasurementValue"]);
                measurement.RuleFor(m => m.Note).MaximumLength(200).WithName(localizer["PropertyName.Note"]);
            });
    }
}
