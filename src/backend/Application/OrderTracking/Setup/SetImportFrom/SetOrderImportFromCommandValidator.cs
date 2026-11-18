namespace KuyumSmart.Application.OrderTracking.Setup.SetImportFrom;

public sealed class SetOrderImportFromCommandValidator : AbstractValidator<SetOrderImportFromCommand>
{
    /// <summary>A year of a tenant's web orders is history, not tracking — and ikas's paging reads it slowly.</summary>
    public const int MaxDaysBack = 366;

    public SetOrderImportFromCommandValidator(ILocalizer localizer, TimeProvider timeProvider) =>
        RuleFor(x => x.ImportFrom)
            .Must(day =>
                day <= timeProvider.GetTenantToday() && day >= timeProvider.GetTenantToday().AddDays(-MaxDaysBack)
            )
            .WithMessage(localizer.Format("Validation.OrderTracking.ImportFrom.Range", MaxDaysBack))
            .WithName(localizer["PropertyName.ImportFrom"]);
}
