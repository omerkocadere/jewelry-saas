namespace KuyumSmart.Application.OrderTracking.Reports.GetOrderTrackingReport;

public sealed class GetOrderTrackingReportQueryValidator : AbstractValidator<GetOrderTrackingReportQuery>
{
    public GetOrderTrackingReportQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Period).IsInEnum().WithName(localizer["PropertyName.ReportPeriod"]);

        // A preset names its own days; two more beside it would be a question with two answers.
        When(
            x => x.Period != ReportPeriod.Custom,
            () =>
            {
                RuleFor(x => x.From).Null().WithName(localizer["PropertyName.From"]);
                RuleFor(x => x.To).Null().WithName(localizer["PropertyName.To"]);
            }
        );

        When(
            x => x.Period == ReportPeriod.Custom,
            () =>
            {
                RuleFor(x => x.From).NotNull().WithName(localizer["PropertyName.From"]);
                RuleFor(x => x.To).NotNull().WithName(localizer["PropertyName.To"]);
                RuleFor(x => x.To)
                    .GreaterThanOrEqualTo(x => x.From)
                    .When(x => x.From.HasValue && x.To.HasValue)
                    .WithName(localizer["PropertyName.To"]);
                RuleFor(x => x.To)
                    .Must((query, to) => to!.Value.DayNumber - query.From!.Value.DayNumber < ReportWindow.MaxDays)
                    .When(x => x.From.HasValue && x.To.HasValue)
                    .WithMessage(localizer.Format("Validation.OrderTracking.Report.TooLong", ReportWindow.MaxDays))
                    .WithName(localizer["PropertyName.To"]);
            }
        );
    }
}
